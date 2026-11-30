using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretTori
{
    internal sealed class ServiceMenuForm : Form
    {
        private bool waitingForCommand;
        private static readonly string[] Actions =
        {
            "Установить или переустановить службу",
            "Удалить службы",
            "Проверить состояние службы",
            "Игровой фильтр",
            "Фильтр IPSet",
            "Автопроверка обновлений",
            "Заменить активные шаблоны",
            "Обновить список IPSet",
            "Обновить файл hosts",
            "Проверить обновления",
            "Запустить диагностику",
            "Запустить тесты"
        };

        public ServiceMenuForm(string root)
        {
            Text = "Настройки ZapretTori";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MainForm.SetWindowSize(this);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10);
            BackColor = MainForm.Canvas;
            ForeColor = MainForm.Ink;
            Padding = new Padding(20, 12, 20, 16);

            var heading = new Label
            {
                Text = "Настройки", Dock = DockStyle.Top, Height = 48,
                Font = new Font("Segoe UI Semibold", 19)
            };
            var list = new ListBox
            {
                Dock = DockStyle.Fill, BackColor = MainForm.Surface, ForeColor = MainForm.Ink,
                BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 32, AccessibleName = "Пункты service.bat"
            };
            list.Items.AddRange(Actions);
            list.DrawItem += DrawAction;
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 45 };
            var open = new Button { Text = "Открыть", Dock = DockStyle.Right, Width = 104 };
            footer.Padding = new Padding(0, 10, 0, 0);
            MainForm.StyleButton(open, MainForm.Accent);
            footer.Controls.Add(open);
            Controls.Add(list);
            Controls.Add(footer);
            Controls.Add(heading);
            AcceptButton = open;
            list.SelectedIndex = 0;
            open.Click += async (sender, args) => await OpenAction(root, list.SelectedIndex + 1);
            list.DoubleClick += async (sender, args) => await OpenAction(root, list.SelectedIndex + 1);
            FormClosing += (sender, args) =>
            {
                if (waitingForCommand && args.CloseReason == CloseReason.UserClosing)
                    args.Cancel = true;
            };
        }

        public static bool IsCommand(int action) => action >= 1 && action <= Actions.Length && (action < 4 || action > 6);
        public static string ActionTitle(int action) => Actions[action - 1];

        private static void DrawAction(object sender, DrawItemEventArgs args)
        {
            if (args.Index < 0)
                return;
            bool selected = (args.State & DrawItemState.Selected) != 0;
            using (var fill = new SolidBrush(selected ? MainForm.Accent : MainForm.Surface))
                args.Graphics.FillRectangle(fill, args.Bounds);

            var textBounds = Rectangle.Inflate(args.Bounds, -12, 0);
            TextRenderer.DrawText(args.Graphics, Actions[args.Index], args.Font, textBounds, MainForm.Ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            args.DrawFocusRectangle();
        }

        private async Task OpenAction(string root, int action)
        {
            if (waitingForCommand || IsDisposed || Disposing || action < 1 || action > Actions.Length)
                return;

            if (!IsCommand(action))
            {
                try
                {
                    using (var editor = new SettingsForm(root, action))
                        MainForm.ShowNextWindow(this, editor);
                }
                catch (Exception error) when (error is System.IO.IOException || error is UnauthorizedAccessException)
                {
                    MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            try
            {
                if (MainForm.IsElevated())
                {
                    using (var command = new ServiceCommandForm(root, action))
                        MainForm.ShowNextWindow(this, command);
                }
                else
                {
                    var info = new ProcessStartInfo(Application.ExecutablePath,
                        "--service-action " + action.ToString(CultureInfo.InvariantCulture))
                    {
                        UseShellExecute = true, Verb = "runas"
                    };
                    double opacity = Opacity;
                    waitingForCommand = true;
                    Enabled = false;
                    Opacity = 0;
                    try
                    {
                        using (var elevated = Process.Start(info))
                        {
                            if (elevated == null)
                                throw new InvalidOperationException("Не удалось открыть выбранный пункт настроек.");
                            await Task.Run(() => elevated.WaitForExit());
                        }
                    }
                    finally
                    {
                        waitingForCommand = false;
                        if (!IsDisposed && !Disposing)
                        {
                            Opacity = opacity;
                            Enabled = true;
                            Activate();
                        }
                    }
                }
            }
            catch (Win32Exception error)
            {
                if (error.NativeErrorCode != 1223 && !IsDisposed && !Disposing)
                    MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (InvalidOperationException error)
            {
                if (!IsDisposed && !Disposing)
                    MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
