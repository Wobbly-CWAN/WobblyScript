// The other PC of the two-PC test: a client without our mods. It joins the host named in its config, says what it sees
// (log lines and pictures), and does what a banner tells it to: "WS2 <seq> <word> <delay s>". It never hosts.
// Every "[selftest]" line but RESULT ends in utc=HHmmss.fff, which the host's "TWOPC step" lines are matched against.
// Join, save redirect and direct IP are ModdingToolkit's tests/NetPartner by way of HostToolsScriptClient.
// Test only, never released. No host address is written to the log.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using HawkNetworking;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WobblyScriptPartner
{
    [BepInPlugin(Guid, "WobblyScript Partner", "0.0.1")]
    public class Partner : BaseUnityPlugin
    {
        public const string Guid = "cwan.wobblyscript.partner";
        private const string P = "[selftest] ";
        private const string OrderStart = "WS2 ";
        private const int MostJoins = 8, MostPictures = 2000, MostNear = 30;
        private const float HostGoneSeconds = 120f, LeastCountMetres = 80f, OriginMetres = 5f;

        private ConfigEntry<bool> _auto, _quit;
        private ConfigEntry<int> _slot, _port, _idle;
        private ConfigEntry<float> _near;
        private ConfigEntry<string> _role, _ip;
        private bool _on, _started, _island, _menu;
        private string _liteWhy, _folder;
        private int _pass, _fail;
        private static ManualLogSource _log;
        private static string _saveRoot;

        public Partner()
        {
            _log = Logger;
            _auto = Config.Bind("SelfTest", "Auto", false, "Join by itself (NetRole = client), then quit. Loads a save slot: use a copy.");
            _quit = Config.Bind("SelfTest", "QuitWhenDone", true, "Quit the game after the RESULT line.");
            _slot = Config.Bind("SelfTest", "SaveSlot", 5, "Save slot to join with.");
            _role = Config.Bind("SelfTest", "NetRole", "", "client; anything else does nothing.");
            _ip = Config.Bind("SelfTest", "NetHostIp", "", "The host's address. Empty: nothing is joined.");
            _port = Config.Bind("SelfTest", "NetPort", 27015, "UDP port the host listens on.");
            _idle = Config.Bind("SelfTest", "NetIdleSeconds", 3600, "The longest the whole run may take (seconds).");
            _near = Config.Bind("SelfTest", "NearMetres", 40f, "How far from this PC's player a NEAR line lists things.");
            _on = _auto.Value && _role.Value.Trim().Equals("client", StringComparison.OrdinalIgnoreCase) && _ip.Value.Trim().Length > 0;
            if (_on) SwitchToLite();   // as early as possible: both network singletons read their type field when first touched
        }

        private void Awake()
        {
            Say($"CONFIG auto={_auto.Value} partner");
            if (!_on) { Say("partner: off (needs [SelfTest] Auto = true, NetRole = client and a NetHostIp)"); return; }
            gameObject.hideFlags |= HideFlags.HideAndDontSave;
            if (!RedirectSaves()) { Logger.LogError(P + "partner: the saves aren't redirected, so it won't touch the network or the saves"); return; }
            SceneManager.sceneLoaded += OnScene;
            Keys.Install(Guid);
            Camera.onPreRender += Drawn;
            StartCoroutine(StartWhenMenu());
        }

        // Without the toolkit this can load after the main menu is already in, so sceneLoaded never reports it.
        private IEnumerator StartWhenMenu()
        {
            while (!_started)
            {
                if (SceneManager.GetActiveScene().name == "MainMenu") { _started = true; _menu = true; StartCoroutine(Run()); yield break; }
                yield return null;
            }
        }

        private void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "WobblyIsland") _island = true;
            if (scene.name == "MainMenu") { _menu = true; _island = false; }
            else if (mode == LoadSceneMode.Single) _menu = false;
            if (scene.name == "MainMenu" && !_started) { _started = true; StartCoroutine(Run()); }
        }

        // ================================================================== the run

        private IEnumerator Run()
        {
            yield return Wait(3f);
            CloseEarlyAccess();
            Say("PLUGINS " + string.Join(" ", Chainloader.PluginInfos.Keys.OrderBy(k => k, StringComparer.Ordinal)));
            var mods = Chainloader.PluginInfos.Keys.Where(k => k.StartsWith("cwan.", StringComparison.OrdinalIgnoreCase) && k != Guid).ToList();
            Check("client [test placement]: this PC has no mods of ours", mods.Count == 0, string.Join(", ", mods));
            Check("client [test placement]: the direct-IP switch applied before the network started",
                _liteWhy == null && Direct(), _liteWhy ?? "");
            if (mods.Count > 0 || !Direct()) { Finish(); yield break; }
            float t0 = Now;
            while (SaveGameManager.Instance == null || SaveGameManager.Instance.GetSaveInfoData() == null)
            {
                if (Now - t0 > 60f) { Check("client: the save list loads", false, "60 s"); Finish(); yield break; }
                yield return null;
            }
            _folder = Path.Combine(Paths.GameRootPath, "WobblyScriptPartner-shots");
            Directory.CreateDirectory(_folder);
            StartCoroutine(WatchBanners());
            new Harmony(Guid + ".keys").Patch(AccessTools.Method(typeof(PlayerCharacterInput), "HandleInput"),
                prefix: new HarmonyMethod(typeof(Partner), nameof(WalkPrefix)));
            StartCoroutine(WatchFrames());
            StartCoroutine(Pictures());
            Say("ORDERS ready");

            int joins = 0, tries = 0;
            float began = Now, gone = Now;   // gone: since when there has been no host
            while (joins < MostJoins && Now - gone < HostGoneSeconds && Now - began < _idle.Value)
            {
                HideGenericPrompt();
                yield return Wait(1f);
                bool cleared = KickedText() == null;
                _island = false;
                Say($"joining the host (try {++tries}, {joins} joins so far)");
                Join();
                float at = Now;
                while (!InWorld() && !(cleared && Now - at > 2f && KickedText() != null) && Now - at < HostGoneSeconds
                       && (Connected() || Now - gone < HostGoneSeconds)) yield return null;
                if (InWorld())
                {
                    yield return Joined(++joins);
                    gone = _lost;
                }
                else
                {
                    // An old screen that never went away says nothing about this try.
                    var screen = cleared ? KickedText() : null;
                    Say(screen != null ? $"join refused: the game's screen says '{OneLine(screen)}'" : $"no join after {Now - at:F0} s");
                }
                if (joins >= MostJoins) break;
                yield return BackToMenu();
                yield return Wait(8f);
            }
            Check("client: joined the host", joins > 0, $"{joins} joins in {tries} tries");
            Check("client: the run ended because the host was gone or the joins ran out", Now - began < _idle.Value,
                joins >= MostJoins ? $"{MostJoins} joins" : $"no host for {Now - gone:F0} s");
            Finish();
        }

        private float _lost;                // when the last stay ended
        private bool _staying;              // in the host's world
        private PlayerController _first;    // this PC's first player: the one that emotes

        // One stay in the host's world, to the disconnect.
        private IEnumerator Joined(int n)
        {
            float t0 = Now;
            _first = LocalPcs()[0];
            _staying = true;
            _quiet = false;   // a new stay starts with periodic pictures, whatever the last one was told
            Say($"in the host's world (join {n})");
            while (Connected() && !_menu && Now - t0 < _idle.Value) yield return null;
            _staying = false;
            _lost = Now;
            Say($"out of the host's world after {_lost - t0:F0} s (join {n})");

            float w = Now;
            while (KickedText() == null && Now - w < 15f) yield return null;
            var screen = KickedText();
            if (screen == null) { Say($"no 'kicked' screen (join {n})"); yield break; }
            Say($"kicked screen: '{OneLine(screen)}' (join {n})");
            // The dialog is up during the load back; the picture waits for the menu.
            w = Now;
            while ((!_menu || Loading()) && Now - w < 30f) yield return null;
            if (!_menu || Loading()) { Say("no picture of the kicked screen: the menu isn't up after 30 s"); yield break; }
            yield return new WaitForEndOfFrame();
            SaveScreen(Stamp() + "-kicked.jpg");
        }

        private IEnumerator BackToMenu()
        {
            float t0 = Now;
            while (!_menu && Now - t0 < 30f) yield return null;
            if (_menu) yield break;
            Say("not on the main menu yet; loading it");
            try { UnitySingleton<GameInstance>.Instance.Load(LoadScene.MainMenu); }
            catch (Exception e) { Say("loading the main menu failed: " + e.Message); }
            t0 = Now;
            while (!_menu && Now - t0 < 90f) yield return null;
            Check("client: back on the main menu", _menu, "");
        }

        // The only call that touches a session: nothing here hosts or advertises one.
        private void Join()
        {
            try
            {
                SaveGameManager.Instance.SetActiveSlot(s =>
                {
                    if (!Direct()) { Check("client: the join is by direct IP", false, "another transport"); return; }
                    var wnm = WobblyNetworkManager.Instance;
                    wnm.SetIpAddress(_ip.Value.Trim());
                    wnm.SetPort((ushort)_port.Value);
                    wnm.JoinServer();
                }, _slot.Value);
            }
            catch (Exception e) { Check("client: the join starts", false, e.GetType().Name + ": " + e.Message.Replace(_ip.Value.Trim(), "<host>")); }
        }

        // ================================================================== orders

        private readonly HashSet<int> _done = new HashSet<int>();

        private void Order(string text)
        {
            var p = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 4 || !int.TryParse(p[1], NumberStyles.Integer, Inv, out int seq)
                || !float.TryParse(p[3], NumberStyles.Float, Inv, out float delay))
            {
                Say($"ORDER bad: '{OneLine(text)}'");
                return;
            }
            if (_done.Add(seq)) StartCoroutine(Obey(seq, p[2], delay));
        }

        private IEnumerator Obey(int seq, string word, float delay)
        {
            string order = $"ORDER {seq} {word}";
            yield return Wait(delay);
            if (!_staying) { Say(order + " failed: not in the world"); yield break; }
            string why = null;
            switch (word)
            {
                case "up": why = Emote("Thumbs Up"); break;
                case "down": why = Emote("Thumbs Down"); break;
                case "downdown":
                    why = Emote("Thumbs Down");
                    yield return Wait(3f);
                    why = Emote("Thumbs Down") ?? why;
                    break;
                case "guest":
                    // The game may drop the request: asked once more.
                    for (int i = 0; i < 2 && LocalPcs().Count < 2 && why == null; i++)
                    {
                        why = AddGuest();
                        float t0 = Now;
                        while (why == null && LocalPcs().Count < 2 && Now - t0 < 20f) yield return null;
                    }
                    if (why == null && LocalPcs().Count < 2) why = "no second local player";
                    break;
                case "unguest":
                    var guest = LocalPcs().FirstOrDefault(pc => pc != _first);
                    if (!guest) break;
                    why = DropGuest(guest);
                    float u0 = Now;
                    while (why == null && LocalPcs().Count > 1 && Now - u0 < 60f) yield return null;
                    if (why == null && LocalPcs().Count > 1) why = "the guest is still in";
                    break;
                case "gas": Keys.Gas = true; break;           // the accelerator of a car, boat or plane, until "gasoff"
                case "gasoff": Keys.Gas = false; break;
                case "walk": _walk = true; break;              // forward held down, until "halt"
                case "halt": _walk = false; break;
                case "quiet": _quiet = true; break;          // no periodic pictures (the load section)
                case "resume": _quiet = false; break;
                case "picture":
                    yield return new WaitForEndOfFrame();
                    if (!_up || Loading()) { why = "the world isn't up"; break; }
                    var name = Stamp();
                    if (!SaveScreen(name + ".jpg")) { why = "no picture"; break; }
                    Say("picture " + name + ".jpg");
                    SaveAbove(name);
                    break;
                default: why = "unknown word"; break;
            }
            Say(why == null ? order + " done" : order + " failed: " + why);
        }

        private string Emote(string key)
        {
            try
            {
                var pc = _first ? _first : LocalPcs()[0];
                pc.GetPlayerCharacter().PlayEmote(key);
                Say($"played the emote '{key}'");
                return null;
            }
            catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
        }

        // As the testing kit's JoinLocalPlayer: a local player without a pad.
        private string AddGuest()
        {
            try
            {
                var manager = UnitySingleton<LocalPlayerManager>.Instance;
                int id = manager.GetAvaliableLocalId();
                var player = id > 0 ? Rewired.ReInput.players.GetPlayer(id) : null;
                if (player == null) return "no free local player, id " + id;
                PlatformInstance.Instance.SetRewiredPlayerByLocalID(id, player);
                int last = SaveGameManager.Instance.GetLastSelectedPlayerSlot();
                LocalPlayerManager.LocalPlayerPlayerSelect[id] = last == 0 ? 1 : 0;   // another profile than player 1's
                manager.ClientRequestLocalPlayerJoin(player);
                Say("asked for a split-screen guest");
                return null;
            }
            catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
        }

        // As the testing kit's DropLocalPlayer.
        private string DropGuest(PlayerController pc)
        {
            try
            {
                var dropout = AccessTools.Method(typeof(LocalPlayerManager), "ClientRequestLocalPlayerDropout");
                if (dropout == null) return "no drop-out method";
                dropout.Invoke(UnitySingleton<LocalPlayerManager>.Instance, new object[] { pc });
                Say("asked to drop the split-screen guest");
                return null;
            }
            catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
        }

        // ================================================================== keys

        private static bool _walk;
        private bool? _controls;

        // The game calls HandleInput only while the controls are on: what it would read from the keyboard is replaced.
        private static bool WalkPrefix(PlayerCharacterInput __instance)
        {
            if (!_walk || !__instance.IsNetworkReady() || !__instance.playerCharacter || !__instance.networkObject.IsOwner()) return true;
            var input = new PlayerInput { vertical = 1f };
            var focus = __instance.cameraFocus;
            input.bGameplayCameraExists = focus != null;
            if (focus)
            {
                var follow = focus as CameraFocusPlayerCharacter;
                if (follow && follow.HasDoneInitialRotation())
                {
                    Vector3 axis = follow.GetRotationAxis();
                    input.xRotationAngle = axis.x;
                    input.yRotationAngle = axis.y;
                }
                else input.yRotationAngle = focus.transform.eulerAngles.y;
                input.bCameraInit = true;
            }
            __instance.EnqueueInput(input);
            return false;
        }

        private void SayControls()
        {
            var pc = _first;
            var character = pc ? pc.GetPlayerCharacter() : null;
            var input = character ? character.GetPlayerCharacterInput() : null;
            if (!input || input.IsControlsEnabled() == _controls) return;
            _controls = input.IsControlsEnabled();
            Say("KEYS controls=" + _controls);
        }

        // ================================================================== what this PC sees

        private float _upSince = -1f, _nextSample, _lastAngleSum;
        private int _angles;
        private bool _up, _sampleFailed;
        private Camera _camera;
        private Quaternion? _lastRotation;
        private double _lastHour = double.NaN;
        private string _lastWeather;
        private readonly List<float> _frames = new List<float>();
        private bool _quiet, _noAbove;
        private float _pictureAt = float.NegativeInfinity;   // when the last picture was done
        private int _leftOut;                                // frames not counted, within 1 s after a picture

        private void Update()
        {
            if (!_on) return;
            try
            {
                SayControls();
                // "World up": in a stay, the loading screen gone for 1 s. A death or a respawn doesn't end it.
                if (_staying && !_menu && _island && !Loading()) { if (_upSince < 0f) _upSince = Now; }
                else _upSince = -1f;
                _up = _upSince >= 0f && Now - _upSince >= 1f;
                if (!_up)
                {
                    _frames.Clear();
                    _leftOut = 0;
                    _lastAngleSum = 0f; _angles = 0; _lastRotation = null;
                    _lastHour = double.NaN; _lastWeather = null;
                    _nextSample = 0f;
                    return;
                }
                // Taking a picture stalls the game: those frames aren't the load's.
                if (Now - _pictureAt < 1f) _leftOut++;
                else _frames.Add(Time.unscaledDeltaTime * 1000f);
                var cam = GameCamera();
                SaySeat();
                double hour = Hour();
                string weather = Weather();
                bool jumped = !double.IsNaN(_lastHour) && !double.IsNaN(hour) && Math.Abs((hour - _lastHour + 36) % 24 - 12) > 0.25;
                bool changed = jumped || (_lastWeather != null && weather != _lastWeather);
                _lastHour = hour; _lastWeather = weather;
                bool due = Now >= _nextSample;
                if (due || changed) Say($"WORLD hour={(double.IsNaN(hour) ? "?" : hour.ToString("F2", Inv))} weather={weather}");
                if (!due) return;
                _nextSample = Now + 1f;
                var follows = _first ? _first.GetPlayerTransform() : null;
                var seat = follows ? follows.GetComponentInParent<ActionEnterExitInteract>() : null;
                var ride = seat ? seat.GetComponentInParent<PlayerVehicle>() : null;
                if (ride) Say($"RIDE {ride.name.Replace("(Clone)", "")} pos={At(ride.transform.position)}");
                if (cam)
                {
                    Say($"CAM pos={At(cam.transform.position)} fwd={cam.transform.forward.x.ToString("F3", Inv)},{cam.transform.forward.y.ToString("F3", Inv)},{cam.transform.forward.z.ToString("F3", Inv)} exact={cam.transform.position.x.ToString("F3", Inv)},{cam.transform.position.y.ToString("F3", Inv)},{cam.transform.position.z.ToString("F3", Inv)} noise={(_angles > 0 ? _lastAngleSum / _angles : 0f).ToString("F3", Inv)}");
                    Things(cam.transform.position);
                }
                Frames();
                _lastAngleSum = 0f; _angles = 0;
            }
            catch (Exception e)
            {
                if (!_sampleFailed) { _sampleFailed = true; Say("sampling failed (later failures aren't logged): " + e.GetType().Name + ": " + e.Message); }
            }
        }

        // The shake is added in OnPreCull and taken off after drawing: the rotation is read in between.
        private void Drawn(Camera drawn)
        {
            if (!_up || drawn != _camera) return;
            var r = drawn.transform.rotation;
            if (_lastRotation.HasValue) { _lastAngleSum += Quaternion.Angle(_lastRotation.Value, r); _angles++; }
            _lastRotation = r;
        }

        private string _lastSeat;

        private void SaySeat()
        {
            var body = _first ? _first.GetPlayerCharacter() : null;
            var follows = _first ? _first.GetPlayerTransform() : null;
            var seat = follows ? follows.GetComponentInParent<ActionEnterExitInteract>() : null;
            var car = seat ? seat.GetComponentInParent<PlayerVehicle>() : null;
            var now = car ? car.name.Replace("(Clone)", "") + " driver=" + (car.GetDriverPlayerController() == _first) : "none";
            var ragdoll = body ? body.GetRagdollController() : null;
            now += " knocked=" + (ragdoll && ragdoll.IsKnockedout());
            if (now == _lastSeat) return;
            _lastSeat = now;
            Say("SEAT " + now);
        }

        private void Things(Vector3 from)
        {
            float nearest = _near.Value, counted = Mathf.Max(nearest, LeastCountMetres);
            var vehicles = FindObjectsOfType<PlayerVehicle>().Where(v => v).Select(v => v.transform).ToList();
            var props = FindObjectsOfType<WorldDynamicObject>().Where(w => w && !w.GetComponentInParent<PlayerVehicle>())
                .Select(w => w.transform).ToList();
            Say($"COUNT props={props.Count(t => (t.position - from).magnitude <= counted)} vehicles={vehicles.Count(t => (t.position - from).magnitude <= counted)}");
            // A thing whose position was never sent is made at (0, 0, 0): there must be none. The count says that this was
            // looked at.
            var origin = props.Where(t => t.position.magnitude <= OriginMetres).ToList();
            Say($"ORIGIN n={origin.Count}");
            foreach (var t in origin.Take(MostNear)) Say($"ORIGIN {t.name}@{At(t.position)}");
            var near = vehicles.Concat(props).Select(t => (t, d: (t.position - from).magnitude)).Where(x => x.d <= nearest)
                .OrderBy(x => x.d).ToList();
            foreach (var x in near.Take(MostNear))
            {
                var all = x.t.GetComponentsInChildren<Renderer>(true);
                Say($"NEAR {x.t.name}@{At(x.t.position)} drawn={all.Count(r => r.enabled && r.gameObject.activeInHierarchy)}/{all.Length} seen={all.Count(r => r.isVisible)}");
            }
            if (near.Count > MostNear) Say($"NEAR stopped at {MostNear} of {near.Count}, the nearest listed");
        }

        // The last second's frame times. All of them are written, so a longer stretch can be computed exactly.
        private void Frames()
        {
            if (_frames.Count == 0)
            {
                if (_leftOut > 0) Say($"FRAMES n=0 left={_leftOut}");
                _leftOut = 0;
                return;
            }
            var sorted = _frames.OrderBy(x => x).ToList();
            int n = sorted.Count, worst = Math.Max(1, (n + 99) / 100);
            float median = n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2f;
            var all = new StringBuilder();
            foreach (var f in _frames) all.Append(all.Length > 0 ? ";" : "").Append(f.ToString("F1", Inv));
            Say($"FRAMES n={n} left={_leftOut} median={median.ToString("F1", Inv)} worst1={sorted.Skip(n - worst).Average().ToString("F1", Inv)} ms={all}");
            _frames.Clear();
            _leftOut = 0;
        }

        private Camera GameCamera()
        {
            if (_camera && _camera.isActiveAndEnabled) return _camera;
            _camera = Camera.main;
            if (!_camera)
                foreach (var c in Camera.allCameras)
                    if (!_camera && c.targetTexture == null && c.cullingMask != 1 << 5) _camera = c;
            return _camera;
        }

        // The hour as WobblyScript reads it (Game/WorldClock.cs).
        private static double Hour() =>
            DayNightCycle.InstanceExists ? (DayNightCycle.Instance.GetTimeOfDay() / 15.0 + 6) % 24 : double.NaN;

        private WeatherSystem _idsOf;
        private List<string> _ids;

        // The weather's id as a script gets it (WobblyScript's Core/WorldChanges.Ids, copied: no reference to the mod).
        private string Weather()
        {
            if (!UnitySingleton<WeatherSystem>.InstanceExists) return "?";
            var w = UnitySingleton<WeatherSystem>.Instance;
            var all = w.GetAllWeatherData();
            var current = w.GetCurrentWeatherData();
            if (all == null || current == null) return "?";
            if (_ids == null || _idsOf != w || _ids.Count != all.Length) { _idsOf = w; _ids = Ids(all.Select(x => x?.data?.name).ToList()); }
            int i = Array.IndexOf(all, current);
            return i >= 0 ? _ids[i] : "?";
        }

        private static List<string> Ids(List<string> names)
        {
            var ids = new List<string>(names.Count);
            var taken = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < names.Count; i++)
            {
                var id = Id(names[i]);
                if (id.Length == 0) id = "weather_" + i;
                var free = id;
                for (int n = 2; !taken.Add(free); n++) free = id + "_" + n;
                ids.Add(free);
            }
            return ids;
        }

        private static string Id(string name)
        {
            if (name == null) return "";
            var text = new StringBuilder(name.Length);
            foreach (var ch in name.ToLowerInvariant())
                if (ch >= 'a' && ch <= 'z' || ch >= '0' && ch <= '9') text.Append(ch);
                else if (text.Length > 0 && text[text.Length - 1] != '_') text.Append('_');
            var id = text.ToString().TrimEnd('_');
            if (id.StartsWith("weather_", StringComparison.Ordinal)) id = id.Substring("weather_".Length);
            foreach (var end in new[] { "_weather", "_weatherdata" })
                if (id.EndsWith(end, StringComparison.Ordinal)) return id.Substring(0, id.Length - end.Length);
            return id;
        }

        // Every banner on screen, not only the first: a notice of the game's own can be up beside ours.
        private IEnumerator WatchBanners()
        {
            var up = new HashSet<string>();
            while (true)
            {
                var now = new HashSet<string>();
                foreach (var p in FindObjectsOfType<UINotificationPrompt>())
                {
                    if (!p || !p.isActiveAndEnabled) continue;
                    var t = p.GetComponentInChildren<TMP_Text>(true);
                    var text = t ? t.GetParsedText() : null;
                    if (!string.IsNullOrWhiteSpace(text)) now.Add(text);   // empty just after it appears: read again
                }
                foreach (var text in now.Where(x => !up.Contains(x)))
                {
                    Say("banner: " + OneLine(text));
                    if (text.StartsWith(OrderStart, StringComparison.Ordinal)) Order(text.Trim());
                }
                up = now;
                yield return new WaitForSecondsRealtime(0.05f);
            }
        }

        private static bool Loading() { var c = UnitySingleton<UILoadingCanvas>.GetRawInstance(); return c && c.IsShowingLoading(); }

        /// <summary>Notes every 10 s under 20 fps (as HostToolsNetTest): there the game's clock runs slower than the wall clock.</summary>
        private IEnumerator WatchFrames()
        {
            while (true)
            {
                float real = Now, game = Time.unscaledTime, scaled = Time.time, last = real, worst = 0f;
                int frames = 0;
                while (Now - real < 10f)
                {
                    yield return null;
                    frames++;
                    worst = Mathf.Max(worst, Now - last);
                    last = Now;
                }
                float took = Now - real;
                if (frames < took * 20f)
                    Say($"slow: {frames / took:F1} fps over {took:F0} s, worst frame {worst * 1000f:F0} ms; clocks: unscaledTime {Time.unscaledTime - game:F1} s, time {Time.time - scaled:F1} s");
            }
        }

        /// <summary>The text of the game's "kicked" screen (an English game), or null.</summary>
        private static string KickedText()
        {
            var hits = FindObjectsOfType<TMP_Text>().Where(t => t && t.isActiveAndEnabled && !t.GetComponentInParent<UINotificationPrompt>())
                .Select(t => t.GetParsedText()).Where(t => t != null && t.IndexOf("kick", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            return hits.Count > 0 ? string.Join(" | ", hits) : null;
        }

        private static void HideGenericPrompt()
        {
            if (!UnitySingleton<UIPromptsCanvas>.InstanceExists) return;
            var c = UnitySingleton<UIPromptsCanvas>.Instance;
            if (c && c.IsShowingGeneric()) c.HideGenericPrompt();
        }

        // ================================================================== pictures

        // A picture a second while the world is up, named after the UTC time; every third also from above. Half size, JPEG.
        private IEnumerator Pictures()
        {
            int taken = 0;
            while (taken < MostPictures)
            {
                if (!_up || _quiet) { yield return null; continue; }
                float at = Now;
                yield return new WaitForEndOfFrame();
                if (!_up || _quiet || Loading()) continue;
                string name = Stamp();
                if (!SaveScreen(name + ".jpg")) yield break;
                if (++taken == 1) Say("pictures: the first one is " + name + ".jpg");
                if (taken % 3 == 0) SaveAbove(name);
                while (Now - at < 1f) yield return null;
            }
            Say($"pictures: the limit of {MostPictures} is reached");
        }

        private void SaveAbove(string name)
        {
            if (_noAbove) return;
            try { FromAbove(Path.Combine(_folder, name + "-top.jpg")); }
            catch (Exception e) { _noAbove = true; Say("no more pictures from above: " + e.GetType().Name + ": " + e.Message); }
            _pictureAt = Now;
        }

        // Call at the end of a frame.
        private bool SaveScreen(string file)
        {
            try
            {
                var full = ScreenCapture.CaptureScreenshotAsTexture();
                var small = RenderTexture.GetTemporary(full.width / 2, full.height / 2, 0);
                var before = RenderTexture.active;
                Graphics.Blit(full, small);
                RenderTexture.active = small;
                var half = new Texture2D(small.width, small.height, TextureFormat.RGB24, false);
                half.ReadPixels(new Rect(0, 0, small.width, small.height), 0, 0);
                half.Apply();
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(small);
                File.WriteAllBytes(Path.Combine(_folder, file), ImageConversion.EncodeToJPG(half, 80));
                Destroy(half);
                Destroy(full);
                _pictureAt = Now;
                if (file.EndsWith("-kicked.jpg", StringComparison.Ordinal)) Say("picture " + file);
                return true;
            }
            catch (Exception e) { Say("no picture: " + e.GetType().Name + ": " + e.Message); return false; }
        }

        // Nobody turns this PC's camera, so whoever stands behind it is in no picture. This one looks down on the player from
        // 8 m, all sides in view. The player is taken to be where the game's camera looks, about 4 m ahead of it.
        private void FromAbove(string file)
        {
            var game = GameCamera();
            if (!game) return;
            var go = new GameObject("WobblyScript partner camera");
            var target = RenderTexture.GetTemporary(640, 640, 24);
            var before = RenderTexture.active;
            try
            {
                var camera = go.AddComponent<Camera>();
                camera.CopyFrom(game);
                camera.enabled = false;
                camera.rect = new Rect(0f, 0f, 1f, 1f);
                camera.fieldOfView = 75f;
                camera.targetTexture = target;
                go.transform.position = game.transform.position + game.transform.forward * 4f + Vector3.up * 8f;
                go.transform.rotation = Quaternion.Euler(90f, game.transform.eulerAngles.y, 0f);
                camera.Render();
                RenderTexture.active = target;
                var picture = new Texture2D(640, 640, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0, 0, 640, 640), 0, 0);
                picture.Apply();
                File.WriteAllBytes(file, ImageConversion.EncodeToJPG(picture, 80));
                Destroy(picture);
                camera.targetTexture = null;
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(target);
                Destroy(go);
            }
        }

        private void Finish()
        {
            Logger.LogInfo($"{P}RESULT {(_fail == 0 ? "PASS" : "FAIL")}: {_pass} passed, {_fail} failed, 0 skipped");
            if (_quit.Value) StartCoroutine(QuitSoon());
        }

        private static IEnumerator QuitSoon() { yield return Wait(3f); Application.Quit(); }

        // ================================================================== the game

        private static List<PlayerController> LocalPcs()
        {
            if (!UnitySingleton<GameInstance>.InstanceExists) return new List<PlayerController>();
            var l = UnitySingleton<GameInstance>.Instance.GetLocalPlayerControllers();
            return l == null ? new List<PlayerController>() : l.Where(p => p).ToList();
        }

        private bool InWorld()
        {
            var l = LocalPcs();
            return _island && Connected() && l.Count > 0 && l[0].GetPlayerCharacter() != null;
        }

        private static bool Connected() => WobblyNetworkManager.InstanceExists && WobblyNetworkManager.Instance.IsConnected();

        private static bool Direct() => HawkNetworkManager.DefaultInstance is LiteNetworkManager;

        private void SwitchToLite()
        {
            try
            {
                if (HawkNetworkManager.InstanceExists || WobblyNetworkManager.InstanceExists) { _liteWhy = "too late: the network singletons already exist"; return; }
                HawkNetworkManager.HawkNetworkManagerType = typeof(LiteNetworkManager);
                WobblyNetworkManager.HawkNetworkManagerType = typeof(WobblyNetworkManager);
                // Both exes: RichPresenceManager casts the transport to SteamP2PNetworkManager on every connect.
                var rp = AccessTools.Method(typeof(RichPresenceManager), "OnConnectToServer");
                if (rp != null) new Harmony(Guid + ".lite").Patch(rp, prefix: new HarmonyMethod(typeof(Partner), nameof(SkipUnlessSteam)));
                _liteWhy = null;
            }
            catch (Exception e) { _liteWhy = e.ToString(); }
        }

        private static bool SkipUnlessSteam() => !Direct();

        private void CloseEarlyAccess()
        {
            try
            {
                var prompts = UnitySingleton<UIPromptsCanvas>.GetRawInstance();
                var showing = typeof(UIPromptsCanvas).GetMethod("IsShowingEarlyAccessPrompt", Type.EmptyTypes);
                var hide = typeof(UIPromptsCanvas).GetMethod("HideEarlyAccessPrompt", new[] { typeof(bool) });
                if (prompts && showing != null && hide != null && (bool)showing.Invoke(prompts, null)) hide.Invoke(prompts, new object[] { true });
            }
            catch (Exception e) { Say("closing the Early Access notice failed: " + e.Message); }
        }

        // The toolkit's SaveIsolation, for a run without it: persistentDataPath/CWAN/<id>/Save/.
        private bool RedirectSaves()
        {
            try
            {
                string file = Path.Combine(Path.Combine(Paths.GameRootPath, "CWAN"), "instance.json");
                if (!File.Exists(file)) { Logger.LogError(P + "partner: not a CWAN copy (no CWAN/instance.json)"); return false; }
                var m = Regex.Match(File.ReadAllText(file), "\"id\"\\s*:\\s*\"(?<id>[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12})\"");
                if (!m.Success) { Logger.LogError(P + "partner: CWAN/instance.json has no valid id"); return false; }
                string id = m.Groups["id"].Value.ToLowerInvariant();
                string root = Application.persistentDataPath + "/CWAN/" + id + "/Save/";
                Directory.CreateDirectory(root);
                var target = AccessTools.Method("SaveGameManager:GetPersistentSavePath");
                if (target == null) { Logger.LogError(P + "partner: SaveGameManager.GetPersistentSavePath not found"); return false; }
                _saveRoot = root;
                new Harmony(Guid + ".saves").Patch(target, postfix: new HarmonyMethod(typeof(Partner), nameof(SavePathPostfix)));
                var info = Harmony.GetPatchInfo(target);
                if (info == null || info.Postfixes.Count == 0) { _saveRoot = null; Logger.LogError(P + "partner: the save redirect patch did not register"); return false; }
                // The runners wait for "saves go to".
                Logger.LogInfo("CWAN copy " + id + ": saves go to " + root + " (redirected by WobblyScriptPartner; no toolkit)");
                return true;
            }
            catch (Exception e) { _saveRoot = null; Logger.LogError(P + "partner: could not redirect saves: " + e); return false; }
        }

        private static void SavePathPostfix(ref string __result) { if (_saveRoot != null) __result = _saveRoot; }

        // ================================================================== log lines

        private void Check(string what, bool ok, string detail)
        {
            if (ok) _pass++; else _fail++;
            Logger.Log(ok ? LogLevel.Info : LogLevel.Error, $"{P}{(ok ? "PASS" : "FAIL")} {what}{(string.IsNullOrEmpty(detail) ? "" : ": " + detail)} utc={Stamp()}");
        }

        private static void Say(string msg) => _log.LogInfo(P + msg + " utc=" + Stamp());

        private static CultureInfo Inv => CultureInfo.InvariantCulture;

        private static string Stamp() => DateTime.UtcNow.ToString("HHmmss.fff", CultureInfo.InvariantCulture);

        private static string OneLine(string text) => text.Replace("\r", "").Replace('\n', '|');

        private static string At(Vector3 p) => p.x.ToString("F1", Inv) + "," + p.y.ToString("F1", Inv) + "," + p.z.ToString("F1", Inv);

        private static float Now => Time.realtimeSinceStartup;

        private static IEnumerator Wait(float seconds)
        {
            float t0 = Now;
            while (Now - t0 < seconds) yield return null;
        }
    }
}
