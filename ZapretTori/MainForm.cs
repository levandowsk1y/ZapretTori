using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZapretTori.Models;
using ZapretTori.Services;

namespace ZapretTori
{
    internal sealed partial class MainForm : Form
    {
        internal static readonly Color Canvas = Color.FromArgb(17, 19, 28);
        internal static readonly Color Surface = Color.FromArgb(32, 35, 49);
        internal static readonly Color Ink = Color.FromArgb(242, 242, 251);
        internal static readonly Color Muted = Color.FromArgb(177, 182, 203);
        internal static readonly Color Accent = Color.FromArgb(67, 51, 117);

        private readonly StrategyService service;
        private readonly List<Strategy> strategies;
        private readonly Dictionary<Strategy, string> results = new Dictionary<Strategy, string>();
        private readonly ComboBox selector;
        private readonly Button power;
        private readonly Button checkButton;
        private readonly Label status;
        private readonly Label elapsed;
        private readonly Label result;
        private readonly Timer timer;
        private readonly Stopwatch uptime = new Stopwatch();
        private Strategy active;
        private readonly List<Process> processes = new List<Process>();
        private readonly Dictionary<Process, Queue<string>> processOutput = new Dictionary<Process, Queue<string>>();
        private bool busy;
        private bool closing;

        public MainForm(string[] startupArgs)
        {
            InitializeComponent();
            service = new StrategyService(StrategyService.FindRoot());
            Text = "ZapretTori";
            StartPosition = FormStartPosition.CenterScreen;
            SetWindowSize(this);
            BackColor = Canvas;
            ForeColor = Ink;
            Font = new Font("Segoe UI", 10);
            DoubleBuffered = true;

            var title = new Label
            {
                Text = "ZapretTori", Font = new Font("Segoe UI Semibold", 18),
                Location = new Point(20, 15), AutoSize = true
            };
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            strategies = service.LoadStrategies();
            var profiles = new Button
            {
                Text = "Профили", Size = new Size(106, 33),
                Location = new Point(ClientSize.Width - 126, 16),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                AccessibleName = "Переключить вкладку"
            };
            StyleButton(profiles, Accent);
            var settings = new Button
            {
                Text = "Настройки", Size = new Size(100, 33),
                Location = new Point(profiles.Left - 108, profiles.Top),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            StyleButton(settings, Surface);
            settings.Click += (sender, args) =>
            {
                try
                {
                    using (var dialog = new ServiceMenuForm(StrategyService.FindRoot()))
                        ShowNextWindow(this, dialog);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    MessageBox.Show(this, error.Message, "Настройки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            selector = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 28,
                BackColor = Surface, ForeColor = Ink,
                Width = 236, Top = 65,
                IntegralHeight = false, AccessibleName = "Стратегия",
                DisplayMember = nameof(Strategy.DisplayName)
            };
            selector.DrawItem += DrawStrategy;
            selector.DropDown += (sender, args) => FitStrategyList();
            foreach (var strategy in strategies)
                selector.Items.Add(strategy);

            elapsed = CenteredLabel(28);
            elapsed.Font = new Font("Consolas", 16, FontStyle.Bold);
            elapsed.ForeColor = Ink;
            status = CenteredLabel(23);
            status.Text = "Стратегия выключена";
            result = CenteredLabel(44);

            power = new Button
            {
                Size = new Size(100, 100), FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand, AccessibleName = "Включить стратегию"
            };
            power.FlatAppearance.BorderSize = 0;
            power.Paint += DrawPower;
            power.SizeChanged += (sender, args) => SetPowerShape();
            SetPowerShape();
            power.Click += async (sender, args) =>
                await Run(active ?? selector.SelectedItem as Strategy, false);

            checkButton = new Button
            {
                Text = "Проверить", Size = new Size(124, 31)
            };
            StyleButton(checkButton, Surface);
            checkButton.Click += async (sender, args) => await Run(selector.SelectedItem as Strategy, true);
            selector.SelectedIndexChanged += (sender, args) => RefreshControls();

            var mainControls = new Control[] { selector, power, elapsed, status, checkButton, result };
            var profilesPage = new Panel
            {
                Name = "ProfilesPage", AccessibleName = "Профили", Visible = false,
                Location = new Point(0, 57), Size = new Size(ClientSize.Width, ClientSize.Height - 57),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = BackColor
            };
            var faceit = service.FaceitProfile();
            var faceitButton = AddProfile(profilesPage, "Faceit CS2 EU", "ZapretTori.CS2.jpg", 0);
            var robRunButton = AddProfile(profilesPage, "Rob Run", "ZapretTori.RobRun.jpeg", 1);
            Controls.AddRange(mainControls);
            Controls.AddRange(new Control[] { title, settings, profiles, profilesPage });
            void ShowProfiles(bool showProfiles)
            {
                foreach (var control in mainControls)
                    control.Visible = !showProfiles;
                profilesPage.Visible = showProfiles;
                profilesPage.BringToFront();
                profiles.Text = showProfiles ? "Главная" : "Профили";
                UpdateElapsed();
            }
            profiles.Click += (sender, args) => ShowProfiles(!profilesPage.Visible);
            faceitButton.Click += async (sender, args) =>
            {
                if (busy)
                    return;
                ShowProfiles(false);
                selector.SelectedItem = strategies.Find(strategy =>
                    string.Equals(Path.GetFileName(strategy.FilePath), "general.bat", StringComparison.OrdinalIgnoreCase));
                await Run(faceit, false, startOnly: true);
            };
            robRunButton.Click += async (sender, args) =>
            {
                if (busy)
                    return;
                ShowProfiles(false);
                await RunRobRun();
            };
            ClientSizeChanged += (sender, args) => PositionControls();
            Shown += (sender, args) => PositionControls();
            PositionControls();
            selector.SelectedItem = strategies.Find(strategy =>
                string.Equals(Path.GetFileName(strategy.FilePath), "general.bat", StringComparison.OrdinalIgnoreCase));
            if (strategies.Count == 0)
                status.Text = "В папке strategies нет файлов general*.bat.";
            RefreshControls();
            timer = new Timer { Interval = 500 };
            timer.Tick += async (sender, args) =>
            {
                UpdateElapsed();
                if (busy || !processes.Exists(process => process.HasExited))
                    return;

                busy = true;
                RefreshControls();
                try
                {
                    string error = DescribeExit(processes.Find(process => process.HasExited));
                    await Stop();
                    ShowStrategyError(error);
                }
                catch (Exception error)
                {
                    status.Text = error.Message;
                }
                finally
                {
                    busy = false;
                    RefreshControls();
                }
            };
            timer.Start();
            FormClosing += CloseWindow;
            FormClosed += (sender, args) => timer.Dispose();
            if (startupArgs.Length == 1 && startupArgs[0] == "--rob-run" && IsElevated())
                Shown += async (sender, args) => await RunRobRun();
            if (startupArgs.Length == 2 && (startupArgs[0] == "--start" || startupArgs[0] == "--check") && IsElevated())
            {
                var requested = strategies.Find(strategy => string.Equals(Path.GetFileName(strategy.FilePath),
                    startupArgs[1], StringComparison.OrdinalIgnoreCase));
                if (string.Equals(startupArgs[1], "cs.bat", StringComparison.OrdinalIgnoreCase))
                    requested = faceit;
                if (requested != null)
                {
                    if (requested != faceit)
                        selector.SelectedItem = requested;
                    Shown += async (sender, eventArgs) => await Run(requested, startupArgs[0] == "--check");
                }
            }
        }

        private static Button AddProfile(Panel page, string title, string resource, int column)
        {
            const int width = 144;
            var cover = new Panel
            {
                Location = new Point(20, 12),
                Size = new Size(width, 172),
                AccessibleName = title
            };
            Bitmap artwork;
            using (var stream = typeof(MainForm).Assembly.GetManifestResourceStream(resource))
            using (var image = Image.FromStream(stream))
                artwork = new Bitmap(image);
            cover.Paint += (sender, args) => DrawProfileCover(args.Graphics, cover.ClientRectangle, artwork);
            cover.Disposed += (sender, args) => artwork.Dispose();

            var button = new Button
            {
                Text = title,
                Location = new Point(cover.Left, cover.Bottom + 8),
                Size = new Size(width, 34)
            };
            StyleButton(button, Accent);
            cover.SizeChanged += (sender, args) =>
            {
                SetRoundedRegion(cover, 16);
                cover.Invalidate();
            };
            SetRoundedRegion(cover, 16);
            page.Controls.AddRange(new Control[] { cover, button });
            void FitCard()
            {
                int margin = Math.Max(12, page.ClientSize.Width / 24);
                int columnWidth = Math.Max(1, (page.ClientSize.Width - margin * 3) / 2);
                int buttonHeight = 34 * page.DeviceDpi / 96;
                int availableHeight = Math.Max(1, page.ClientSize.Height - cover.Top - buttonHeight - 8 - margin);
                int coverWidth = Math.Min(width * page.DeviceDpi / 96, Math.Min(columnWidth,
                    Math.Max(1, availableHeight * 289 / 346)));
                int left = margin + column * (coverWidth + 16 * page.DeviceDpi / 96);
                cover.SetBounds(left, cover.Top, coverWidth,
                    Math.Max(1, coverWidth * 346 / 289));
                button.SetBounds(cover.Left, cover.Bottom + 8, cover.Width, buttonHeight);
            }
            page.SizeChanged += (sender, args) => FitCard();
            FitCard();
            return button;
        }

        private static void DrawProfileCover(Graphics graphics, Rectangle bounds, Image artwork)
        {
            if (bounds.Width == 0 || bounds.Height == 0)
                return;

            float scale = Math.Max((float)bounds.Width / artwork.Width, (float)bounds.Height / artwork.Height);
            float width = bounds.Width / scale;
            float height = bounds.Height / scale;
            var crop = new RectangleF((artwork.Width - width) / 2, (artwork.Height - height) / 2, width, height);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(artwork, bounds, crop, GraphicsUnit.Pixel);
        }

        private static void DrawStrategy(object sender, DrawItemEventArgs args)
        {
            var combo = (ComboBox)sender;
            bool selected = (args.State & DrawItemState.Selected) != 0 &&
                (args.State & DrawItemState.ComboBoxEdit) == 0;
            using (var background = new SolidBrush(selected ? Accent : Surface))
                args.Graphics.FillRectangle(background, args.Bounds);
            if (args.Index < 0)
                return;

            var textBounds = Rectangle.Inflate(args.Bounds, -10, 0);
            TextRenderer.DrawText(args.Graphics, combo.GetItemText(combo.Items[args.Index]), args.Font,
                textBounds, combo.Enabled ? Ink : Muted, TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            args.DrawFocusRectangle();
        }

        internal static void StyleButton(Button button, Color background)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = background;
            button.ForeColor = Ink;
            button.Font = new Font("Segoe UI Semibold", 10);
            button.Cursor = Cursors.Hand;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(background, .14f);
            button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(background, .12f);
            button.SizeChanged += (sender, args) => SetRoundedRegion(button, button.Height);
            SetRoundedRegion(button, button.Height);
        }

        internal static void ShowNextWindow(Form current, Form next)
        {
            double opacity = current.Opacity;
            // Hiding a modal form ends its ShowDialog loop and lets the caller dispose it.
            current.Opacity = 0;
            try
            {
                next.ShowInTaskbar = true;
                next.ShowDialog(current);
            }
            finally
            {
                if (!current.IsDisposed && !current.Disposing)
                {
                    current.Opacity = opacity;
                    current.Activate();
                }
            }
        }

        internal static void SetWindowSize(Form form)
        {
            form.FormBorderStyle = FormBorderStyle.FixedSingle;
            form.MaximizeBox = false;
            form.ClientSize = new Size(640, 530);
        }

        private static void SetRoundedRegion(Control control, int diameter)
        {
            diameter = Math.Min(diameter, Math.Min(control.Width, control.Height));
            if (diameter < 2)
                return;
            using (var outline = new GraphicsPath())
            {
                outline.AddArc(0, 0, diameter, diameter, 180, 90);
                outline.AddArc(control.Width - diameter, 0, diameter, diameter, 270, 90);
                outline.AddArc(control.Width - diameter, control.Height - diameter, diameter, diameter, 0, 90);
                outline.AddArc(0, control.Height - diameter, diameter, diameter, 90, 90);
                outline.CloseFigure();
                var previous = control.Region;
                control.Region = new Region(outline);
                previous?.Dispose();
            }
        }
        internal static bool IsElevated()
        {
            using (var identity = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        private void RestartElevated(string arguments)
        {
            var info = new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                Arguments = arguments,
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                UseShellExecute = true,
                Verb = "runas"
            };

            try
            {
                using (var elevated = Process.Start(info))
                {
                    if (elevated == null)
                        throw new InvalidOperationException("Не удалось открыть ZapretTori с правами администратора.");
                }
                Close();
            }
            catch (Win32Exception error) when (error.NativeErrorCode == 1223)
            {
                status.Text = "Запрос прав администратора отменён.";
            }
            catch (Exception error)
            {
                status.Text = $"Запуск с правами администратора завершился ошибкой. {error.Message}";
            }
        }

        private async Task Run(Strategy strategy, bool check, bool startOnly = false)
        {
            if (busy || strategy == null)
                return;
            if (!IsElevated())
            {
                RestartElevated((check ? "--check" : "--start") + " \"" +
                    Path.GetFileName(strategy.FilePath) + "\"");
                return;
            }
            busy = true;
            RefreshControls();
            try
            {
                bool exited = processes.Exists(process => process.HasExited);
                bool stopOnly = active == strategy && !check && !startOnly && !exited;
                if (active != strategy || stopOnly || exited)
                {
                    if (!stopOnly)
                        service.Validate(strategy);
                    await Stop();
                    if (stopOnly)
                        return;

                    status.Text = $"Запуск · {strategy.DisplayName}";
                    await StartTracked(strategy);
                    uptime.Restart();
                    RefreshControls();
                }

                if (check)
                {
                    result.Text = "Проверка HTTPS…";
                    string report = await service.Check();
                    EnsureRunning();
                    results[strategy] = report;
                }
                status.Text = $"Активна · {strategy.DisplayName}";
            }
            catch (Exception error)
            {
                ShowStrategyError(error.Message);
                if (check)
                    results[strategy] = "Проверка прервана";
            }
            finally
            {
                busy = false;
                RefreshControls();
            }
        }

        private async Task RunRobRun()
        {
            if (busy)
                return;
            if (!IsElevated())
            {
                RestartElevated("--rob-run");
                return;
            }

            var candidates = strategies.FindAll(StrategyService.IsRobRunCandidate);
            if (candidates.Count == 0)
            {
                status.Text = "Rob Run · стратегии FAKE TLS AUTO ALT не найдены.";
                return;
            }

            busy = true;
            RefreshControls();
            Strategy previous = active;
            try
            {
                await Stop();
                await service.StopPreviousStrategies();
                Strategy winner = null;
                long bestTime = long.MaxValue;
                var report = new List<string>();
                foreach (var candidate in candidates)
                {
                    status.Text = $"Rob Run · проверка {candidate.DisplayName}";
                    try
                    {
                        await StartTracked(candidate);
                        long? delay = await service.MeasureRoblox();
                        EnsureRunning();
                        report.Add(delay.HasValue ? $"{candidate.DisplayName} · {delay} мс" :
                            $"{candidate.DisplayName} · нет ответа");
                        if (delay.HasValue && delay.Value < bestTime)
                        {
                            winner = candidate;
                            bestTime = delay.Value;
                        }
                    }
                    catch (Exception error) when (error is InvalidOperationException ||
                        error is Win32Exception || error is IOException)
                    {
                        report.Add($"{candidate.DisplayName} · сбой запуска");
                    }
                    await Stop();
                    result.Text = string.Join("   |   ", report);
                }

                if (winner == null)
                {
                    if (previous != null)
                    {
                        await StartTracked(previous);
                        uptime.Restart();
                    }
                    status.Text = "Rob Run · ни одна стратегия не получила ответ.";
                    return;
                }

                await StartTracked(winner);
                uptime.Restart();
                selector.SelectedItem = winner;
                results[winner] = $"Roblox HTTPS · {bestTime} мс";
                status.Text = $"Rob Run · активна {winner.DisplayName}";
            }
            catch (Exception error)
            {
                status.Text = error.Message;
            }
            finally
            {
                busy = false;
                RefreshControls();
            }
        }

        private async Task StartTracked(Strategy strategy)
        {
            await service.StopPreviousStrategies();
            active = strategy;
            try
            {
                foreach (string script in service.GetScripts(strategy))
                {
                    var process = service.Start(script);
                    processes.Add(process);
                    var lines = new Queue<string>();
                    processOutput.Add(process, lines);
                    process.OutputDataReceived += (sender, args) => RecordProcessLine(lines, args.Data);
                    process.ErrorDataReceived += (sender, args) => RecordProcessLine(lines, args.Data);
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    await Task.Delay(900);
                    EnsureRunning();
                }
            }
            catch
            {
                await Stop();
                throw;
            }
        }

        private void EnsureRunning()
        {
            var exited = processes.Find(process => process.HasExited);
            if (exited != null)
                throw new InvalidOperationException(DescribeExit(exited));
        }

        private static void RecordProcessLine(Queue<string> lines, string line)
        {
            if (string.IsNullOrWhiteSpace(line))
                return;
            lock (lines)
            {
                if (lines.Count == 12)
                    lines.Dequeue();
                lines.Enqueue(line.Trim());
            }
        }

        private string DescribeExit(Process process)
        {
            string message = $"Стратегия завершилась. Код выхода {process.ExitCode}.";
            if (processOutput.TryGetValue(process, out var lines))
            {
                lock (lines)
                {
                    if (lines.Count > 0)
                        message += Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, lines);
                }
            }
            return message;
        }

        private void ShowStrategyError(string message)
        {
            status.Text = message.Split('\r', '\n')[0];
            MessageBox.Show(this, message, "Запуск стратегии", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private async Task Stop()
        {
            foreach (var process in processes.ToArray())
            {
                await service.Stop(process);
                processes.Remove(process);
                processOutput.Remove(process);
                process.Dispose();
            }
            active = null;
            uptime.Reset();
            status.Text = "Стратегия выключена";
        }
        private Label CenteredLabel(int height)
        {
            return new Label
            {
                Height = height, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Muted, AutoEllipsis = true
            };
        }

        private void PositionControls()
        {
            int width = ClientSize.Width;
            int height = ClientSize.Height;
            if (WindowState == FormWindowState.Minimized || width < 2 || height < 2)
                return;

            int center = width / 2;
            int inset = 12 * DeviceDpi / 96;
            int contentWidth = Math.Max(1, width - inset * 2);
            selector.Width = Math.Max(1, Math.Min(contentWidth, Math.Min(width * 2 / 3, 520 * DeviceDpi / 96)));
            selector.Left = center - selector.Width / 2;
            FitStrategyList();

            int gap = Math.Max(4, inset / 2);
            checkButton.Width = Math.Min(contentWidth, Math.Min(selector.Width, Math.Max(124, width / 4)));
            int top = selector.Bottom + elapsed.Height + gap * 2;
            int bottom = height - inset - status.Height - checkButton.Height - result.Height - gap * 4;
            int diameter = Math.Max(1, Math.Min(Math.Min(width / 3, height / 4),
                Math.Min(180 * DeviceDpi / 96, bottom - top)));
            int powerTop = Math.Max(top, Math.Min((height - diameter) / 2, bottom - diameter));
            power.SetBounds(center - diameter / 2, powerTop, diameter, diameter);
            elapsed.SetBounds(inset, power.Top - elapsed.Height - gap, contentWidth, elapsed.Height);
            status.SetBounds(inset, power.Bottom + gap, contentWidth, status.Height);
            checkButton.Location = new Point(center - checkButton.Width / 2, status.Bottom + gap);
            result.SetBounds(inset, checkButton.Bottom + gap, contentWidth, result.Height);
        }

        private void FitStrategyList()
        {
            int border = Math.Max(2, SystemInformation.BorderSize.Height * 2);
            int availableHeight = Math.Max(1, ClientSize.Height - selector.Bottom - 12 * DeviceDpi / 96);
            int rows = Math.Max(1, Math.Min(selector.Items.Count, (availableHeight - border) / selector.ItemHeight));
            selector.DropDownWidth = Math.Max(1, selector.Width);
            selector.DropDownHeight = rows * selector.ItemHeight + border;
        }

        private void SetPowerShape()
        {
            using (var shape = new GraphicsPath())
            {
                shape.AddEllipse(0, 0, power.Width, power.Height);
                var oldRegion = power.Region;
                power.Region = new Region(shape);
                oldRegion?.Dispose();
            }
        }

        private void DrawPower(object sender, PaintEventArgs args)
        {
            var graphics = args.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float size = power.Width;
            var fill = uptime.IsRunning ? Color.FromArgb(24, 117, 95) : Color.FromArgb(69, 61, 147);
            var bounds = new RectangleF(0, 0, size - 1, size - 1);
            var highlight = uptime.IsRunning ? Color.FromArgb(31, 160, 131) : Color.FromArgb(124, 91, 226);
            using (var brush = new LinearGradientBrush(bounds, highlight, fill, 55f))
                graphics.FillEllipse(brush, 0, 0, size - 1, size - 1);
            using (var ring = new Pen(Color.FromArgb(82, Color.White), 1f))
                graphics.DrawEllipse(ring, 4, 4, size - 9, size - 9);
            using (var pen = new Pen(power.Enabled ? ForeColor : Color.FromArgb(163, 168, 192), size * .052f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                graphics.DrawArc(pen, size * .30f, size * .32f, size * .40f, size * .40f, -52, 284);
                graphics.DrawLine(pen, size * .50f, size * .26f, size * .50f, size * .46f);
            }
            if (power.Focused)
                ControlPaint.DrawFocusRectangle(graphics, new Rectangle((int)(size * .20f),
                    (int)(size * .20f), (int)(size * .60f), (int)(size * .60f)));
        }

        private void UpdateElapsed()
        {
            elapsed.Visible = power.Visible && uptime.IsRunning;
            if (uptime.IsRunning)
            {
                var time = uptime.Elapsed;
                elapsed.Text = $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
            }
        }

        private void RefreshControls()
        {
            var selected = selector.SelectedItem as Strategy;
            selector.Enabled = !busy && strategies.Count > 0;
            power.Enabled = !busy && (selected != null || active != null);
            power.AccessibleName = active == null ? "Включить стратегию" : "Остановить стратегию";
            checkButton.Enabled = !busy && selected != null;
            if (selected != null && results.TryGetValue(selected, out string text))
                result.Text = text;
            else
                result.Text = string.Empty;
            UpdateElapsed();
            power.Invalidate();
        }
        private async void CloseWindow(object sender, FormClosingEventArgs args)
        {
            if (closing || processes.Count == 0 && !busy)
                return;
            args.Cancel = true;
            if (busy)
            {
                status.Text = "Дождитесь завершения текущей операции.";
                return;
            }
            busy = true;
            RefreshControls();
            try
            {
                await Stop();
                closing = true;
                Close();
            }
            catch (Exception error)
            {
                status.Text = error.Message;
            }
            finally
            {
                busy = false;
                if (!closing)
                    RefreshControls();
            }
        }
    }
}

