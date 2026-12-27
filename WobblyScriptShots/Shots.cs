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

        private bool island;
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
        }
    }
}
