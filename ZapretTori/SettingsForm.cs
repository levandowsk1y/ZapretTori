using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace ZapretTori
{
    internal sealed class SettingsForm : Form
    {
        private const string DefaultPorts = "1024-65535";
        private const string DisabledIpSet = "203.0.113.113/32";
        private static readonly string[] GameModes = { "disabled", "all", "tcp", "udp" };

        private readonly string gameFile;
        private readonly string updatesFile;
        private readonly string ipSetFile;
        private readonly ComboBox gameMode;
        private readonly TextBox tcp;
        private readonly TextBox udp;
        private readonly ComboBox ipSet;
        private readonly CheckBox updates;
        private readonly Label feedback;

        public SettingsForm(string root, int action)
        {
            gameFile = Path.Combine(root, "utils", "game_filter.enabled");
            updatesFile = Path.Combine(root, "utils", "check_updates.enabled");
            ipSetFile = Path.Combine(root, "lists", "ipset-all.txt");
            Text = ServiceMenuForm.ActionTitle(action);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10);
            BackColor = MainForm.Canvas;
            ForeColor = MainForm.Ink;
            MainForm.SetWindowSize(this);

            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(22, 16, 22, 16),
                ColumnCount = 1, AutoScroll = true
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var title = new Label
            {
                Text = Text, AutoSize = true, Font = new Font("Segoe UI Semibold", 20),
                Margin = new Padding(0, 0, 0, 14)
            };
            content.Controls.Add(title);
            gameMode = MakeSelector("Выключен", "TCP и UDP", "Только TCP", "Только UDP");
            if (action == 4)
                AddField(content, "Режим", gameMode);

            tcp = MakeTextBox();
            udp = MakeTextBox();
            var ports = new TableLayoutPanel { ColumnCount = 2, Height = 66, Dock = DockStyle.Top, Margin = Padding.Empty };
            ports.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            ports.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            var tcpField = MakePortField("Порты TCP", tcp);
            tcpField.Padding = new Padding(0, 0, 6, 0);
            var udpField = MakePortField("Порты UDP", udp);
            udpField.Padding = new Padding(6, 0, 0, 0);
            ports.Controls.Add(tcpField, 0, 0);
            ports.Controls.Add(udpField, 1, 0);
            if (action == 4)
                content.Controls.Add(ports);

            ipSet = MakeSelector("Список IP-адресов", "Фильтр выключен", "Любые IP-адреса");
            if (action == 5)
                AddField(content, "Режим", ipSet);
            updates = new CheckBox
            {
                Text = "Автопроверка обновлений при запуске BAT",
                AutoSize = true, Margin = new Padding(0, 9, 0, 8)
            };
            if (action == 6)
                content.Controls.Add(updates);

            feedback = new Label
            {
                Text = action == 6 ? "Настройка действует при ручном запуске BAT." :
                    "Изменения применятся при следующем запуске стратегии.",
                ForeColor = MainForm.Muted, Dock = DockStyle.Top, Height = 39,
                Margin = new Padding(0, 2, 0, 4)
            };
            content.Controls.Add(feedback);
            var actions = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft, Height = 38,
                Dock = DockStyle.Top, Margin = Padding.Empty
            };
            var save = new Button { Text = "Сохранить", Size = new Size(116, 32) };
            var cancel = new Button { Text = "Закрыть", Size = new Size(94, 32), DialogResult = DialogResult.Cancel };
            MainForm.StyleButton(save, MainForm.Accent);
            MainForm.StyleButton(cancel, MainForm.Surface);
            actions.Controls.AddRange(new Control[] { save, cancel });
            content.Controls.Add(actions);
            Controls.Add(content);
            AcceptButton = save;
            CancelButton = cancel;

            if (action == 4)
                ReadGameSettings();
            if (action == 5)
                ipSet.SelectedIndex = ReadIpSetMode();
            if (action == 6)
                updates.Checked = File.Exists(updatesFile);
            save.Click += (sender, args) => SaveSettings(action);
            Disposed += (sender, args) =>
            {
                if (action != 4)
                {
                    gameMode.Dispose();
                    ports.Dispose();
                }
                if (action != 5)
                    ipSet.Dispose();
                if (action != 6)
                    updates.Dispose();
            };
        }

        private static ComboBox MakeSelector(params string[] values)
        {
            var selector = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
                BackColor = MainForm.Surface, ForeColor = MainForm.Ink
            };
            selector.Items.AddRange(values);
            return selector;
        }

        private static TextBox MakeTextBox() => new TextBox
        {
            BackColor = MainForm.Surface, ForeColor = MainForm.Ink, BorderStyle = BorderStyle.FixedSingle
        };

        private static Panel MakePortField(string label, Control field)
        {
            var panel = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var caption = new Label { Text = label, ForeColor = MainForm.Muted, Dock = DockStyle.Top, Height = 24 };
            field.Dock = DockStyle.Top;
            panel.Controls.Add(field);
            panel.Controls.Add(caption);
            field.AccessibleName = label;
            return panel;
        }

        private static void AddField(TableLayoutPanel layout, string label, Control field)
        {
            layout.Controls.Add(new Label
            {
                Text = label, ForeColor = MainForm.Muted, AutoSize = true, Margin = new Padding(0, 0, 0, 4)
            });
            field.Dock = DockStyle.Top;
            field.AccessibleName = label;
            field.Margin = new Padding(0, 0, 0, 10);
            layout.Controls.Add(field);
        }

        private void ReadGameSettings()
        {
            string mode = GameModes[0];
            tcp.Text = udp.Text = DefaultPorts;
            if (File.Exists(gameFile))
            {
                foreach (string line in File.ReadLines(gameFile))
                {
                    string[] parts = line.Split(new[] { '=' }, 2);
                    string key = parts[0].Trim().ToLowerInvariant();
                    if (parts.Length == 1 && Array.IndexOf(GameModes, key) > 0)
                        mode = key;
                    if (parts.Length != 2)
                        continue;

                    string value = parts[1].Trim();
                    switch (key)
                    {
                        case "mode": mode = value.ToLowerInvariant(); break;
                        case "tcp": tcp.Text = value; break;
                        case "udp": udp.Text = value; break;
                    }
                }
            }
            gameMode.SelectedIndex = Math.Max(0, Array.IndexOf(GameModes, mode));
        }

        private int ReadIpSetMode()
        {
            if (!File.Exists(ipSetFile))
                return 2;
            string contents = File.ReadAllText(ipSetFile);
            if (contents.Length == 0)
                return 2;
            return contents.Contains(DisabledIpSet) ? 1 : 0;
        }

        private void SaveSettings(int action)
        {
            try
            {
                switch (action)
                {
                    case 4:
                        string tcpPorts = NormalizePorts(tcp.Text, "TCP");
                        string udpPorts = NormalizePorts(udp.Text, "UDP");
                        string gameSettings = $"mode={GameModes[gameMode.SelectedIndex]}\r\ntcp={tcpPorts}\r\nudp={udpPorts}\r\n";
                        WriteSettings(gameFile, Encoding.ASCII.GetBytes(gameSettings));
                        break;
                    case 5:
                        SaveIpSetMode(ipSet.SelectedIndex);
                        break;
                    case 6:
                        if (updates.Checked && !File.Exists(updatesFile))
                            WriteSettings(updatesFile, Encoding.ASCII.GetBytes("ENABLED\r\n"));
                        if (!updates.Checked && File.Exists(updatesFile))
                            File.Delete(updatesFile);
                        break;
                }
                feedback.Text = action == 6 ? "Сохранено. Настройка действует при ручном запуске BAT." :
                    "Сохранено. Изменения применятся при следующем запуске стратегии.";
                feedback.ForeColor = Color.FromArgb(146, 222, 189);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is FormatException)
            {
                feedback.Text = error.Message;
                feedback.ForeColor = Color.FromArgb(255, 170, 179);
            }
        }

        private void SaveIpSetMode(int mode)
        {
            int current = ReadIpSetMode();
            if (current == mode)
                return;

            string backup = ipSetFile + ".backup";
            if (mode == 0)
            {
                if (!File.Exists(backup))
                    throw new IOException("Резервная копия IPSet отсутствует.");
                WriteSettings(ipSetFile, File.ReadAllBytes(backup));
                return;
            }

            if (current == 0)
                WriteSettings(backup, File.ReadAllBytes(ipSetFile));
            WriteSettings(ipSetFile, mode == 1 ? Encoding.ASCII.GetBytes(DisabledIpSet + "\r\n") : Array.Empty<byte>());
        }

        private static string NormalizePorts(string text, string protocol)
        {
            string value = text.Replace(" ", "");
            foreach (string token in value.Split(','))
            {
                string[] range = token.Split('-');
                if (range.Length > 2 || !range.All(IsPort) ||
                    (range.Length == 2 && int.Parse(range[0], CultureInfo.InvariantCulture) > int.Parse(range[1], CultureInfo.InvariantCulture)))
                    throw new FormatException($"Укажи порты {protocol} от 1 до 65535, например 27015,27020-27030.");
            }
            return value;
        }

        private static bool IsPort(string value) =>
            value.Length >= 1 && value.Length <= 5 && value[0] != '0' &&
            value.All(character => character >= '0' && character <= '9') &&
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port <= 65535;

        private static void WriteSettings(string path, byte[] contents)
        {
            string staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(staged, contents);
                if (File.Exists(path))
                    File.Replace(staged, path, null);
                else
                    File.Move(staged, path);
            }
            finally
            {
                if (File.Exists(staged))
                    File.Delete(staged);
            }
        }
    }
}
