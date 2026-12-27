// Photographs the screen every 1.5 s while the island is loaded, into <game>/WobblyScriptShots-shots/. A file is named
// after the UTC time it was taken (HHmmss.fff), which the host's "TWOPC step" lines are matched against. Half size, JPEG.
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WobblyScriptShots
{
    [BepInPlugin("cwan.wobblyscript.shots", "WobblyScript Shots", "0.0.1")]
    public class ShotsPlugin : BaseUnityPlugin
    {
        private const float Period = 1.5f;
        private const int Most = 600;

        private bool island, above = true;
        private int taken;

        private void Awake()
        {
            // The game destroys objects it doesn't know about.
            gameObject.hideFlags |= HideFlags.HideAndDontSave;
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                if (scene.name == "WobblyIsland") island = true;
                if (scene.name == "MainMenu") island = false;
            };
            StartCoroutine(Take());
        }

        private IEnumerator Take()
        {
            var folder = Path.Combine(Paths.GameRootPath, "WobblyScriptShots-shots");
            Directory.CreateDirectory(folder);
            while (taken < Most)
            {
                yield return new WaitForSecondsRealtime(Period);
                if (!island) continue;
                yield return new WaitForEndOfFrame();
                try { Save(folder); }
                catch (Exception e)
                {
                    Logger.LogWarning("no picture: " + e.GetType().Name + ": " + e.Message);
                    yield break;
                }
            }
        }

        private void Save(string folder)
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
            var name = DateTime.UtcNow.ToString("HHmmss.fff", CultureInfo.InvariantCulture) + ".jpg";
            File.WriteAllBytes(Path.Combine(folder, name), ImageConversion.EncodeToJPG(half, 80));
            Destroy(half);
            Destroy(full);
            taken++;
            if (!above) return;
            try { FromAbove(Path.Combine(folder, name.Replace(".jpg", "-top.jpg"))); }
            catch (Exception e) { above = false; Logger.LogWarning("no more pictures from above: " + e.GetType().Name + ": " + e.Message); }
        }

        // Nobody turns this PC's camera, so whoever stands behind it is in no picture. This one looks down on the player from
        // 8 m, all sides in view. The player is taken to be where the game's camera looks, about 4 m ahead of it.
        private static void FromAbove(string file)
        {
            var game = Camera.main;
            foreach (var c in Camera.allCameras)
                if (!game && c.targetTexture == null && c.cullingMask != 1 << 5) game = c;
            if (!game) return;
            var go = new GameObject("WobblyScript shots camera");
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
    }
}
