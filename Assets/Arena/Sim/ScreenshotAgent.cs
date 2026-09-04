using System;
using System.Collections;
using System.IO;
using Arena.Core.AI;
using Arena.Game;
using UnityEngine;

namespace Arena.Sim
{
    /// <summary>
    /// Drives the game through its screens and captures each one.
    ///
    /// Exists because "the UI compiles and throws no exceptions" says nothing about
    /// whether it is legible or well composed, and that is most of what a UI is for.
    /// This walks the home screen, both difficulty states, the HUD mid-fight and the
    /// results screen, and writes a PNG of each so the layout can actually be looked at.
    ///
    ///   LivingRoomArena.exe -arena-shots C:\path\to\output
    ///
    /// It doubles as the capture tool for marketing stills.
    /// </summary>
    public sealed class ScreenshotAgent : MonoBehaviour
    {
        public int SuperSize = 1;

        string _outputDir;
        ArenaSimBootstrap _boot;
        MatchRunner _match;
        Ui.ArenaUiRoot _ui;

        void Start()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] != "-arena-shots") continue;
                _outputDir = args[i + 1];
                break;
            }
            if (string.IsNullOrEmpty(_outputDir)) return;

            Directory.CreateDirectory(_outputDir);
            _boot = FindAnyObjectByType<ArenaSimBootstrap>();
            _match = FindAnyObjectByType<MatchRunner>();
            _ui = FindAnyObjectByType<Ui.ArenaUiRoot>();

            // The soak autopilot would start a match immediately and skip the menu.
            if (_boot != null) _boot.AutoStart = false;

            StartCoroutine(CaptureSequence());
        }

        IEnumerator CaptureSequence()
        {
            // Let the first frame settle so layout groups have run.
            yield return new WaitForSeconds(1.5f);
            yield return Shot("01-home-medium");

            if (_ui != null)
            {
                _ui.ToggleDifficulty();
                yield return new WaitForSeconds(0.4f);
                yield return Shot("02-home-hard");
                _ui.ToggleDifficulty();
                yield return new WaitForSeconds(0.4f);
            }

            // A room the gate refuses, so the failure state is captured too - it is the
            // screen most likely to be seen by someone else's room and the least likely
            // to be looked at during development.
            if (_boot != null)
            {
                _boot.Load(SimRoomPreset.Cupboard);
                yield return new WaitForSeconds(0.8f);
                yield return Shot("03-home-blocked");

                _boot.Load(SimRoomPreset.OpenPlan);
                yield return new WaitForSeconds(0.8f);
                yield return Shot("04-home-openplan");

                _boot.Load(SimRoomPreset.LivingRoom);
                yield return new WaitForSeconds(0.8f);
            }

            // Into a fight, with the autopilot shooting so the HUD has real numbers.
            if (_boot != null)
            {
                _boot.StartMatch();
                _boot.AutoStart = true;
            }

            yield return new WaitForSeconds(6f);
            yield return Shot("05-hud-wave1");

            yield return new WaitForSeconds(12f);
            yield return Shot("06-hud-later");

            // Wait for the run to end so the results screen is real rather than staged.
            float deadline = Time.time + 90f;
            while (Time.time < deadline && (_match == null || _match.State != MatchState.Over))
                yield return new WaitForSeconds(0.5f);

            yield return new WaitForSeconds(0.6f);
            yield return Shot("07-results");

            Debug.Log("[Shots] Capture sequence complete: " + _outputDir);
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        /// <summary>Reports where each canvas actually ended up, for the VR layout.</summary>
        void LogCanvases()
        {
            var cam = Camera.main;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var rt = (RectTransform)c.transform;
                string onScreen = "n/a";
                if (cam != null && c.renderMode == RenderMode.WorldSpace)
                {
                    var vp = cam.WorldToViewportPoint(rt.position);
                    onScreen = $"vp=({vp.x:0.00},{vp.y:0.00},{vp.z:0.00})";
                }
                string kids = "";
                for (int i = 0; i < rt.childCount; i++)
                {
                    var k = (RectTransform)rt.GetChild(i);
                    kids += $" [{k.name} active={k.gameObject.activeSelf} size={k.rect.size}]";
                }
                Debug.Log(
                    $"[Canvas] {c.name} active={c.gameObject.activeInHierarchy} mode={c.renderMode} " +
                    $"pos={rt.position} size={rt.sizeDelta} scale={rt.lossyScale.x:0.00000} " +
                    $"{onScreen}{kids}");
            }
        }

        IEnumerator Shot(string name)
        {
            LogCanvases();

            string path = Path.Combine(_outputDir, name + ".png");
            ScreenCapture.CaptureScreenshot(path, SuperSize);

            // CaptureScreenshot is asynchronous and writes at end of frame; without a
            // couple of frames' grace the file is empty or missing.
            yield return null;
            yield return new WaitForEndOfFrame();
            yield return new WaitForSeconds(0.5f);

            Debug.Log($"[Shots] {name} -> {path}");
        }
    }
}
