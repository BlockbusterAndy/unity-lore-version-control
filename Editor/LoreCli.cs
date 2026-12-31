using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;

[assembly: InternalsVisibleTo("BlockbusterAndy.VersionControl.Editor.Tests")]

namespace BlockbusterAndy.VersionControl
{
    /// <summary>What one lore command printed, and whether it worked.</summary>
    internal readonly struct LoreResult
    {
        public readonly bool Ok;
        public readonly string Output;
        public readonly string Error;

        public LoreResult(bool ok, string output, string error)
        {
            Ok = ok;
            Output = output;
            Error = error;
        }
    }

    /// <summary>
    /// Runs the lore program without blocking the editor. Commands run with --json, which prints one event per line;
    /// <see cref="LoreParser"/> reads them.
    /// </summary>
    internal static class LoreCli
    {
        const string ExePathKey = "BlockbusterAndy.Lore.ExePath";

        // Where Lore's installer puts it, and other common places. Unity keeps the PATH it was started with, and on
        // macOS doesn't see the shell's PATH at all, so an installed lore may only be found here.
        static readonly string[] HomeFolders = { ".local/bin", "bin" };

        public static string ExeName =>
            UnityEngine.Application.platform == UnityEngine.RuntimePlatform.WindowsEditor ? "lore.exe" : "lore";

        /// <summary>Where the lore program is, or null. The picked path wins, then PATH, then the usual folders.</summary>
        public static string FindExe()
        {
            string picked = EditorPrefs.GetString(ExePathKey, string.Empty);
            if (File.Exists(picked)) return picked;

            foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
            {
                if (folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0) continue;
                string candidate = Path.Combine(folder.Trim(), ExeName);
                if (folder.Length > 0 && File.Exists(candidate)) return candidate;
            }

            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (string folder in HomeFolders)
            {
                string installed = Path.Combine(home, folder, ExeName);
                if (File.Exists(installed)) return installed;
            }

            return null;
        }

        public static void SetExe(string path) => EditorPrefs.SetString(ExePathKey, path);

        /// <summary>Runs one command in <paramref name="root"/>. Never throws; a failure is in the result.</summary>
        public static async Task<LoreResult> RunAsync(string root, params string[] args)
        {
            string exe = FindExe();
            if (exe == null) return new LoreResult(false, string.Empty, "The lore program was not found.");

            var info = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--json " + JoinArguments(args),
                WorkingDirectory = root,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            try
            {
                return await Task.Run(() =>
                {
                    using (Process process = Process.Start(info))
                    {
                        Task<string> errors = process.StandardError.ReadToEndAsync();
                        string output = process.StandardOutput.ReadToEnd();
                        process.WaitForExit();

                        if (process.ExitCode == 0) return new LoreResult(true, output, string.Empty);
                        string message = LoreParser.ParseError(output);
                        if (string.IsNullOrEmpty(message)) message = errors.Result.Trim();
                        if (string.IsNullOrEmpty(message)) message = "lore stopped with code " + process.ExitCode + ".";
                        return new LoreResult(false, output, message);
                    }
                });
            }
            catch (Exception e)
            {
                return new LoreResult(false, string.Empty, e.Message);
            }
        }

        /// <summary>Quotes arguments the way Windows programs split them (backslashes only matter before a quote).</summary>
        internal static string JoinArguments(params string[] args)
        {
            var line = new StringBuilder();
            foreach (string arg in args)
            {
                if (line.Length > 0) line.Append(' ');
                if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '\n', '\r', '\v', '"' }) < 0)
                {
                    line.Append(arg);
                    continue;
                }

                line.Append('"');
                int backslashes = 0;
                foreach (char c in arg)
                {
                    if (c == '\\')
                    {
                        backslashes++;
                        continue;
                    }

                    line.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes);
                    backslashes = 0;
                    line.Append(c);
                }

                line.Append('\\', backslashes * 2).Append('"');
            }

            return line.ToString();
        }
    }
}
