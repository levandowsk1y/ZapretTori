using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using ZapretTori.Models;

namespace ZapretTori.Services
{
    public sealed class StrategyService
    {
        private readonly string root;

        public StrategyService(string root) => this.root = root;

        public static string FindRoot()
        {
            for (var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                 directory != null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "service.bat")) &&
                    Directory.Exists(Path.Combine(directory.FullName, "strategies")))
                    return directory.FullName;
            }

            throw new DirectoryNotFoundException("Папка со стратегиями не найдена. Запустите программу из комплекта ZapretNet.");
        }

        public List<Strategy> LoadStrategies()
        {
            string directory = Path.Combine(root, "strategies");
            return Directory.EnumerateFiles(directory, "general*.bat")
                .Concat(Directory.EnumerateFiles(directory, "game-*.bat"))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path =>
                {
                    string stem = Path.GetFileNameWithoutExtension(path);
                    bool game = stem.StartsWith("game-", StringComparison.OrdinalIgnoreCase);
                    string name = game ? stem.Substring(5) : stem.Substring("general".Length).Trim(' ', '(', ')');
                    return new Strategy { DisplayName = name.Length == 0 ? "Default" : name, FilePath = path };
                }).ToList();
        }

        public Strategy FaceitProfile() => new Strategy
        {
            DisplayName = "Faceit CS2 EU",
            FilePath = Path.Combine(root, "strategies", "cs.bat")
        };

        private static bool IsFaceit(Strategy strategy) =>
            string.Equals(Path.GetFileName(strategy.FilePath), "cs.bat", StringComparison.OrdinalIgnoreCase);

        public IEnumerable<string> GetScripts(Strategy strategy)
        {
            if (IsFaceit(strategy))
                yield return Path.Combine(root, "strategies", "general.bat");
            yield return strategy.FilePath;
        }

        public void Validate(Strategy strategy)
        {
            var required = GetScripts(strategy);
            if (IsFaceit(strategy))
                required = required.Concat(new[]
                {
                    Path.Combine(root, "lists", "cs.txt"),
                    Path.Combine(root, "bin", "winws.exe"),
                    Path.Combine(root, "bin", "quic_initial_dbankcloud_ru.bin")
                });

            var missing = required.Where(path => !File.Exists(path)).Select(Path.GetFileName).ToArray();
            if (missing.Length != 0)
                throw new FileNotFoundException("Не найдены файлы: " + string.Join(", ", missing));
        }

        public Process Start(string script)
        {
            var info = HiddenCommand(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /v:off /s /c \"\"%ZAPRET_TORI_SCRIPT%\"\"");
            info.EnvironmentVariables["ZAPRET_TORI"] = "1";
            info.EnvironmentVariables["ZAPRET_TORI_SCRIPT"] = script;
            info.EnvironmentVariables["NO_UPDATE_CHECK"] = "1";
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;

            return Process.Start(info);
        }

        public async Task StopPreviousStrategies()
        {
            await Task.Run(() => StopWorkspaceProcesses());
        }

        private void StopWorkspaceProcesses()
        {
            var conflicts = new List<string>();
            foreach (string name in new[] { "winws", "winws2" })
            {
                string expectedPath = Path.GetFullPath(Path.Combine(root, "bin", name + ".exe"));
                foreach (var process in Process.GetProcessesByName(name))
                {
                    using (process)
                    {
                        string description = $"{name}.exe (PID {process.Id})";
                        try
                        {
                            if (process.HasExited)
                                continue;
                            string executable = process.MainModule?.FileName;
                            if (!string.Equals(executable, expectedPath, StringComparison.OrdinalIgnoreCase))
                            {
                                conflicts.Add(description);
                                continue;
                            }
                            process.Kill();
                            if (!process.WaitForExit(5000))
                                conflicts.Add(description);
                        }
                        catch (InvalidOperationException)
                        {
                            // The process exited while its executable path was being inspected.
                        }
                        catch (System.ComponentModel.Win32Exception)
                        {
                            conflicts.Add(description);
                        }
                    }
                }
            }
            if (conflicts.Count > 0)
                throw new InvalidOperationException(
                    "Не удалось автоматически остановить эти процессы. Проверь другую копию Zapret или настройки службы." +
                    Environment.NewLine + string.Join(Environment.NewLine, conflicts));
        }

        public async Task Stop(Process process)
        {
            if (process.HasExited)
                return;

            using (var cleanup = Process.Start(HiddenCommand(
                Path.Combine(Environment.SystemDirectory, "taskkill.exe"), $"/pid {process.Id} /t /f")))
            {
                await Task.Run(() =>
                {
                    if (!cleanup.WaitForExit(5000) || !process.WaitForExit(1000))
                        throw new InvalidOperationException("Не удалось остановить стратегию.");
                });
            }
        }

        private ProcessStartInfo HiddenCommand(string file, string arguments)
        {
            return new ProcessStartInfo(file, arguments)
            {
                WorkingDirectory = root,
                UseShellExecute = false,
                CreateNoWindow = true
            };
        }

        public async Task<string> Check()
        {
            using (var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(7) })
            {
                var results = await Task.WhenAll(
                    Probe(client, "Discord", "https://discord.com/api/v10/gateway"),
                    Probe(client, "YouTube", "https://www.youtube.com/robots.txt"));
                return string.Join(Environment.NewLine, results);
            }
        }

        public static bool IsRobRunCandidate(Strategy strategy)
        {
            string file = Path.GetFileName(strategy.FilePath);
            return new[] { "", "2", "3", "4" }.Any(suffix => string.Equals(
                file, $"general (FAKE TLS AUTO ALT{suffix}).bat", StringComparison.OrdinalIgnoreCase));
        }

        public async Task<long?> MeasureRoblox()
        {
            using (var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(4) })
            {
                long total = 0;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Get, "https://www.roblox.com/robots.txt"))
                    {
                        request.Headers.ConnectionClose = true;
                        var timer = Stopwatch.StartNew();
                        try
                        {
                            using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead))
                            {
                                if (!response.IsSuccessStatusCode)
                                    return null;
                                total += timer.ElapsedMilliseconds;
                            }
                        }
                        catch (Exception error) when (error is HttpRequestException || error is TaskCanceledException)
                        {
                            return null;
                        }
                    }
                }
                return total / 2;
            }
        }

        private static async Task<string> Probe(HttpClient client, string name, string url)
        {
            var timer = Stopwatch.StartNew();
            try
            {
                using (var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
                {
                    return response.IsSuccessStatusCode
                        ? $"{name}  ·  {timer.ElapsedMilliseconds} мс"
                        : $"{name}  ·  HTTP {(int)response.StatusCode}";
                }
            }
            catch (TaskCanceledException)
            {
                return $"{name}  ·  тайм-аут";
            }
            catch (HttpRequestException)
            {
                return $"{name}  ·  ошибка соединения";
            }
        }
    }
}
