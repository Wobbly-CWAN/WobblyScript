using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using WobblyScript.Core;
using LogLevel = WobblyScript.Core.LogLevel;

namespace WobblyScript
{
    /// <summary>
    /// The cameras that scripts give players. The game's "for sale" sign carries a camera point: a fixed camera is such a
    /// sign, turned so that the point is where the camera should be. Every PC shows it without the mod.
    /// </summary>
    internal sealed class CameraSigns
    {
        private const string Prefab = "b5cc890674dd25548b0e777685e44c16";      // ForSaleSign
        private const float ArriveSeconds = 5f;

        private sealed class Sign
        {
            public View View;
            public ModWorldObject Obj;
            /// <summary>Null until the sign stands.</summary>
            public CameraFocus Point;
            public bool Asked, Answered, Remade, Failed;
        }

        private sealed class Player
        {
            /// <summary>Null: their own camera is to be given back.</summary>
            public View? View;
            public Action<string> Done;
            /// <summary>The sign of <see cref="View"/>, and the one the camera is on; either may be null.</summary>
            public SharedSigns<Sign>.Sign Wanted, Shown;
            /// <summary>What the game was last given; null: nothing yet.</summary>
            public CameraFocus Set;
            public bool Pending;
            public double Deadline;
        }

        private readonly GameHost host;
        private readonly Dictionary<uint, Player> players = new Dictionary<uint, Player>();
        private readonly SharedSigns<Sign> signs;
        // Where the camera point sits in the sign's own frame, read once from the prefab.
        private AsyncOperationHandle<GameObject> loading;
        private bool isLoading, isRead;
        private Vector3 pointFromRoot;
        private Quaternion pointTurn;

        public CameraSigns(GameHost host)
        {
            this.host = host;
            signs = new SharedSigns<Sign>(s => host.Guarded("removing a camera sign", () => Remove(s), false));
        }

        public void SetView(uint id, View? view, Action<string> done)
        {
            players.TryGetValue(id, out var p);
            if (p == null)
            {
                if (!view.HasValue) return;
                players.Add(id, p = new Player());
            }
            var old = p.Wanted;
            p.Wanted = view.HasValue && !view.Value.Other.HasValue ? signs.Take(view.Value, v => new Sign { View = v }) : null;
            Give(old);
            p.View = view;
            p.Done = done;
            p.Pending = true;
            p.Deadline = host.RealTime + ArriveSeconds;
            Advance(id, p);
        }

        public bool HasView(uint id)
        {
            if (!players.TryGetValue(id, out var p) || !p.View.HasValue || p.Pending) return true;
            return host.Guarded("reading a player's camera", () =>
            {
                var controller = Controller(id);
                if (controller == null) return true;
                var focus = Focus(controller, p);
                return Shows(controller, focus);
            }, true);
        }

        /// <summary>Called once a frame: signs arrive, cameras that are due are set, unused signs go.</summary>
        public void Pump()
        {
            foreach (var id in players.Keys.ToList())
                if (players.TryGetValue(id, out var p)) Advance(id, p);
            signs.Pump(host.RealTime);
        }

        /// <summary>The world is going, and everything in it.</summary>
        public void Clear()
        {
            players.Clear();
            signs.Clear();
        }

        private void Advance(uint id, Player p)
        {
            bool ok = host.Guarded("setting a player's camera", () =>
            {
                var controller = Controller(id);
                if (controller == null) Forget(id, p);
                else if (p.Pending) Apply(id, p, controller);
                return true;
            }, false);
            if (ok) return;
            if (p.View.HasValue) p.Done(Reasons.NotNow);
            else Forget(id, p);
        }

        private void Apply(uint id, Player p, object controller)
        {
            if (!p.View.HasValue)
            {
                // Between two bodies there is nothing to give back to: asked again at the next frame.
                // Not Unity's null: a camera point that was destroyed still has the player's camera on it.
                if ((object)p.Set != null)
                {
                    var own = FocusOf(controller);
                    if (own) Show(controller, own);
                    else if (Current(controller) == p.Set) return;
                }
                Forget(id, p);
                return;
            }
            var focus = Focus(controller, p);
            if (!focus)
            {
                // Somebody watched who has no body is waited for.
                if (p.Wanted != null && (p.Wanted.Thing.Failed || host.RealTime >= p.Deadline)) p.Done(Reasons.NotNow);
                return;
            }
            if (!Shows(controller, focus)) Show(controller, focus);
            p.Set = Current(controller);
            p.Pending = false;
            var old = p.Shown;
            p.Shown = p.Wanted != null ? signs.Take(p.View.Value, v => new Sign { View = v }) : null;
            Give(old);
        }

        private void Forget(uint id, Player p)
        {
            Give(p.Wanted);
            Give(p.Shown);
            players.Remove(id);
        }

        private void Give(SharedSigns<Sign>.Sign sign)
        {
            if (sign != null) signs.Give(sign, host.RealTime);
        }

        /// <summary>Where this view looks from now; null while there is nothing to show.</summary>
        private CameraFocus Focus(object controller, Player p)
        {
            var other = p.View.Value.Other;
            if (!other.HasValue) return Point(p.Wanted.Thing);
            var watched = Controller(other.Value);
            return watched == null ? null : FocusOf(watched);
        }

        private CameraFocus Point(Sign s)
        {
            if ((object)s.Point != null)
            {
                if (s.Point && s.Obj.IsValid) return s.Point;
                // The game removed it: made again, once.
                if (s.Remade) s.Failed = true;
                else
                {
                    s.Remade = true;
                    s.Asked = s.Answered = false;
                }
                s.Point = null;
                s.Obj = null;
            }
            if (!s.Failed && !s.Asked && ReadPrefab(s)) Spawn(s);
            return s.Point;
        }

        private bool ReadPrefab(Sign s)
        {
            if (isRead) return true;
            if (!isLoading)
            {
                loading = Addressables.LoadAssetAsync<GameObject>(Prefab);
                isLoading = true;
            }
            if (!loading.IsDone) return false;
            var prefab = loading.Result;
            var point = prefab ? PointOf(prefab) : null;
            if (point)
            {
                var root = prefab.transform;
                pointFromRoot = Quaternion.Inverse(root.rotation) * (point.transform.position - root.position);
                pointTurn = Quaternion.Inverse(root.rotation) * point.transform.rotation;
                isRead = true;
            }
            else s.Failed = true;
            Addressables.Release(loading);
            isLoading = false;
            return isRead;
        }

        private static CameraFocus PointOf(GameObject go) =>
            go.GetComponentsInChildren<CameraFocusLookAt>(true).FirstOrDefault(c => c.gameObject.name == "CameraFocus");

        private void Spawn(Sign s)
        {
            var from = new Vector3(s.View.From.X, s.View.From.Y, s.View.From.Z);
            var at = new Vector3(s.View.At.X, s.View.At.Y, s.View.At.Z);
            var turn = Quaternion.LookRotation(at - from) * Quaternion.Inverse(pointTurn);
            var position = from - turn * pointFromRoot;
            s.Asked = true;
            ModWorldObjects.SpawnStanding(Prefab, position, turn, new ModStandingOptions { Works = true }, (result, o) =>
            {
                s.Obj = o;
                if (result != ModRespawnResult.Done || o == null)
                {
                    s.Answered = s.Failed = true;
                    return;
                }
                o.PutDown(position, turn, down =>
                {
                    s.Answered = true;
                    if (down == ModRespawnResult.Done) s.Point = PointOf(o.GameObject);
                    s.Failed = !s.Point;
                });
            });
        }

        // False while it is on the way, or in the frame it appeared.
        private static bool Remove(Sign s)
        {
            if (s.Asked && !s.Answered) return false;
            return s.Obj == null || !s.Obj.IsValid || s.Obj.Delete();
        }

        // The game's calls, each in its own method, so one a game version lacks throws to the caller.
        private static object Controller(uint id)
        {
            var p = Net.PlayerById(id);
            return p != null && p.IsValid ? p.GameController : null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static CameraFocus Current(object controller) => ((PlayerController)controller).GetCurrentCameraFocus();

        /// <summary>The game gives a second player on this PC a copy of the point, on the same object.</summary>
        private static bool Shows(object controller, CameraFocus focus)
        {
            var now = Current(controller);
            return now && focus && (now == focus || now.gameObject == focus.gameObject);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Show(object controller, CameraFocus focus) => ((PlayerController)controller).SetOwnerCameraFocus(focus);

        /// <summary>The camera of the vehicle they sit in, else of their character; null without either.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static CameraFocus FocusOf(object controller)
        {
            var pc = (PlayerController)controller;
            var interactor = pc.GetPlayerControllerInteractor();
            if (interactor != null && interactor.HasEnteredAction())
            {
                var seat = ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction());
                var focus = seat ? seat.GetCameraFocus() : null;
                if (focus) return focus;
            }
            var character = pc.GetPlayerCharacter();
            return character ? character.GetCameraFocus() : null;
        }
    }
}
