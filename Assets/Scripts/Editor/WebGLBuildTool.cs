#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SlotMachine.Editor
{
    /// <summary>
    /// Builds an uncompressed WebGL player to <c>Build/WebGL</c>.
    /// Applies a post-build JSPI patch for Unity 6.7 Issue #28227 on mobile touch browsers.
    /// </summary>
    public static class WebGLBuildTool
    {
        private const string MenuPath = "Tools/Slot Machine/Build WebGL";
        private const string ScenePath = "Assets/Scenes/SlotMachine.unity";
        private const string OutputDirectory = "Build/WebGL";
        private const string FrameworkJsRelativePath = "Build/WebGL.framework.js";
        private const string JspiDisableFlag = "-sJSPI=0";

        /// <summary>
        /// Validates WebGL build support, applies browser/GitHub Pages-safe PlayerSettings,
        /// strips <c>-sJSPI=0</c> (incompatible with Unity 6000.7.1f1's precompiled <c>CoreModule</c>),
        /// builds <c>Assets/Scenes/SlotMachine.unity</c> into <c>Build/WebGL</c>, applies the Fix B
        /// post-build safeguard in <c>WebGL.framework.js</c>, and logs the <see cref="BuildReport"/> summary.
        /// </summary>
        [MenuItem(MenuPath)]
        public static void BuildWebGL()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                Debug.LogError(
                    "[WebGLBuildTool] WebGL Build Support is not installed for Unity " +
                    $"{Application.unityVersion}.\n" +
                    "Install it via Unity Hub → Installs → (Gear icon on 6000.7.1f1) → " +
                    "Add Modules → Web Build Support, then restart Unity and re-run " +
                    $"'{MenuPath}'.");
                return;
            }

            if (!File.Exists(ScenePath))
            {
                Debug.LogError(
                    $"[WebGLBuildTool] Scene '{ScenePath}' not found. Run " +
                    "'Tools/Slot Machine/Build Complete Scene and Assets' first.");
                return;
            }

            // Configure hosting-friendly defaults (especially for GitHub Pages / simple local servers
            // that do not serve Brotli or Gzip Content-Encoding response headers).
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.runInBackground = true;

            // Strip -sJSPI=0 if left over from an earlier attempt: Unity 6000.7.1f1's precompiled
            // CoreModule_Dynamic.a references JS_SetInterval / JS_ClearInterval, which MainLoop.js
            // only emits when #if JSPI is enabled.
            string previousArgs = PlayerSettings.WebGL.emscriptenArgs;
            string cleanedArgs = RemoveEmscriptenFlag(previousArgs, JspiDisableFlag);
            if (!string.Equals(previousArgs, cleanedArgs, StringComparison.Ordinal))
            {
                PlayerSettings.WebGL.emscriptenArgs = cleanedArgs;
                Debug.Log($"[WebGLBuildTool] Removed '{JspiDisableFlag}' from PlayerSettings.WebGL.emscriptenArgs (now: '{cleanedArgs}').");
            }

            Directory.CreateDirectory(OutputDirectory);

            BuildPlayerOptions buildOptions = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = OutputDirectory,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(buildOptions);
            BuildSummary summary = report.summary;
            double totalSizeMb = summary.totalSize / (1024d * 1024d);
            string fullOutputPath = Path.GetFullPath(OutputDirectory);

            string summaryMessage =
                $"[WebGLBuildTool] Build {summary.result} | " +
                $"Size: {totalSizeMb:F2} MB ({summary.totalSize:N0} bytes) | " +
                $"Duration: {summary.totalTime.TotalSeconds:F2}s | " +
                $"Errors: {summary.totalErrors} | Warnings: {summary.totalWarnings} | " +
                $"Output: {fullOutputPath}";

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log(summaryMessage);
                VerifyAndSafeguardJspi(Path.Combine(OutputDirectory, FrameworkJsRelativePath));
            }
            else
            {
                Debug.LogError(summaryMessage);
            }
        }

        private static string RemoveEmscriptenFlag(string existingArgs, string flag)
        {
            if (string.IsNullOrWhiteSpace(existingArgs))
            {
                return string.Empty;
            }

            string[] tokens = existingArgs.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> kept = new List<string>(tokens.Length);
            bool removed = false;

            for (int i = 0; i < tokens.Length; i++)
            {
                if (string.Equals(tokens[i], flag, StringComparison.Ordinal))
                {
                    removed = true;
                    continue;
                }

                kept.Add(tokens[i]);
            }

            return removed ? string.Join(" ", kept) : existingArgs;
        }

        private static void VerifyAndSafeguardJspi(string frameworkJsPath)
        {
            LogRspJspiTokens();

            if (!File.Exists(frameworkJsPath))
            {
                Debug.LogError($"[WebGLBuildTool] Post-build JSPI check failed: '{frameworkJsPath}' not found.");
                return;
            }

            string content = File.ReadAllText(frameworkJsPath);
            Regex isAsyncMarkerRegex = new Regex(@"_JS_CallAsLongAsNoExceptionsSeen\s*\.\s*isAsync\s*=\s*true\s*;?");
            MatchCollection markerMatches = isAsyncMarkerRegex.Matches(content);

            if (markerMatches.Count == 0)
            {
                Debug.Log(
                    "[WebGLBuildTool] JSPI disabled cleanly via '-sJSPI=0' " +
                    "(native non-JSPI MainLoop.js path; '_JS_CallAsLongAsNoExceptionsSeen.isAsync=true' not present).");
                return;
            }

            if (markerMatches.Count != 1)
            {
                Debug.LogError(
                    $"[WebGLBuildTool] Fix B aborted without modifying '{frameworkJsPath}': " +
                    $"expected exactly 1 '_JS_CallAsLongAsNoExceptionsSeen.isAsync=true' match, found {markerMatches.Count}.");
                return;
            }

            // Match the async declaration and its inner await call without fragile assumptions
            // about whitespace or minification, preserving ExceptionsSeen/errorHandler logic verbatim.
            Regex asyncDeclRegex = new Regex(@"async\s+function\s+_JS_CallAsLongAsNoExceptionsSeen\s*\(\s*(\w+)\s*\)");
            MatchCollection declMatches = asyncDeclRegex.Matches(content);
            if (declMatches.Count != 1)
            {
                Debug.LogError(
                    $"[WebGLBuildTool] Fix B aborted without modifying '{frameworkJsPath}': " +
                    $"expected exactly 1 async declaration for '_JS_CallAsLongAsNoExceptionsSeen', found {declMatches.Count}.");
                return;
            }

            string paramName = declMatches[0].Groups[1].Value;
            Regex awaitCallRegex = new Regex(@"await\s+jspiPromising\s*\(\s*" + Regex.Escape(paramName) + @"\s*\)\s*\(\s*\)");
            MatchCollection awaitMatches = awaitCallRegex.Matches(content);
            if (awaitMatches.Count != 1)
            {
                Debug.LogError(
                    $"[WebGLBuildTool] Fix B aborted without modifying '{frameworkJsPath}': " +
                    $"expected exactly 1 'await jspiPromising({paramName})()' call, found {awaitMatches.Count}.");
                return;
            }

            string patched = asyncDeclRegex.Replace(
                content,
                $"function _JS_CallAsLongAsNoExceptionsSeen({paramName})",
                count: 1);
            patched = awaitCallRegex.Replace(
                patched,
                $"getWasmTableEntry({paramName})()",
                count: 1);
            patched = isAsyncMarkerRegex.Replace(
                patched,
                string.Empty,
                count: 1);

            bool markerStillPresent = Regex.IsMatch(patched, @"_JS_CallAsLongAsNoExceptionsSeen\s*\.\s*isAsync\b");
            bool asyncStillPresent = Regex.IsMatch(patched, @"async\s+function\s+_JS_CallAsLongAsNoExceptionsSeen\b");
            if (markerStillPresent || asyncStillPresent)
            {
                Debug.LogError(
                    $"[WebGLBuildTool] Fix B post-patch self-check failed; '{frameworkJsPath}' was NOT modified.");
                return;
            }

            File.WriteAllText(frameworkJsPath, patched);
            Debug.Log(
                "[WebGLBuildTool] Applied Fix B post-build safeguard to make " +
                "'_JS_CallAsLongAsNoExceptionsSeen' synchronous and confirmed " +
                "'_JS_CallAsLongAsNoExceptionsSeen.isAsync' is no longer present.");
        }

        private static void LogRspJspiTokens()
        {
            const string rspDir = "Library/Bee/artifacts/rsp";
            try
            {
                if (!Directory.Exists(rspDir))
                {
                    Debug.Log($"[WebGLBuildTool] RSP directory '{rspDir}' not found; skipping -sJSPI token check.");
                    return;
                }

                string latestRsp = null;
                DateTime latestWriteUtc = DateTime.MinValue;
                string[] files = Directory.GetFiles(rspDir, "*.rsp");
                for (int i = 0; i < files.Length; i++)
                {
                    string content = File.ReadAllText(files[i]);
                    if (content.IndexOf("-sJSPI=", StringComparison.Ordinal) < 0)
                    {
                        continue;
                    }

                    DateTime writeUtc = File.GetLastWriteTimeUtc(files[i]);
                    if (writeUtc > latestWriteUtc)
                    {
                        latestWriteUtc = writeUtc;
                        latestRsp = files[i];
                    }
                }

                if (latestRsp == null)
                {
                    Debug.Log("[WebGLBuildTool] No Bee linker .rsp containing '-sJSPI=' was found.");
                    return;
                }

                string rspContent = File.ReadAllText(latestRsp);
                MatchCollection matches = Regex.Matches(rspContent, @"-sJSPI=[^\s""']+");
                List<string> tokens = new List<string>(matches.Count);
                for (int i = 0; i < matches.Count; i++)
                {
                    tokens.Add(matches[i].Value);
                }

                Debug.Log($"[WebGLBuildTool] Linker RSP '{latestRsp}' -sJSPI tokens (in order): [{string.Join(", ", tokens)}]");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WebGLBuildTool] Could not inspect Bee linker RSP files: {ex.Message}");
            }
        }
    }
}
#endif
