using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretTori
{
    internal sealed class ServiceCommandForm : Form
    {
        private readonly RichTextBox output;
        private readonly TextBox input;
        private readonly Button send;
        private Process process;
        private bool running;
        private bool closing;

        public ServiceCommandForm(string root, int action)
        {
            Text = ServiceMenuForm.ActionTitle(action);
            StartPosition = FormStartPosition.CenterScreen;
            MainForm.SetWindowSize(this);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10);
            BackColor = MainForm.Canvas;
            ForeColor = MainForm.Ink;
            Padding = new Padding(16);

            var status = new Label { Text = "Выполняется…", Dock = DockStyle.Top, Height = 28 };
            output = new RichTextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                ScrollBars = RichTextBoxScrollBars.Vertical, WordWrap = true, DetectUrls = false,
                BorderStyle = BorderStyle.None, BackColor = MainForm.Surface,
                ForeColor = MainForm.Ink, Font = new Font("Segoe UI", 10), AccessibleName = "Вывод команды"
            };
            var actions = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 44, ColumnCount = 2, Padding = new Padding(0, 8, 0, 0)
            };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            input = new TextBox
            {
                Dock = DockStyle.Fill, BackColor = MainForm.Surface, ForeColor = MainForm.Ink,
                AccessibleName = "Ответ команде", BorderStyle = BorderStyle.FixedSingle
            };
            send = new Button { Text = "Отправить", Dock = DockStyle.Fill, Margin = Padding.Empty };
            MainForm.StyleButton(send, MainForm.Accent);
            actions.Controls.Add(input, 0, 0);
            actions.Controls.Add(send, 1, 0);
            Controls.Add(output);
            Controls.Add(actions);
            Controls.Add(status);
            AcceptButton = send;

            send.Click += (sender, args) =>
            {
                if (!running)
                {
                    Close();
                    return;
                }
                try
                {
                    process.StandardInput.WriteLine(input.Text);
                    input.Clear();
                    input.Focus();
                }
                catch (IOException)
                {
                    status.Text = "Команда завершает работу…";
                }
            };
            FormClosing += (sender, args) =>
            {
                closing = true;
                StopCommand();
            };
            Shown += async (sender, args) => await Run(root, action, status);
        }

        private async Task Run(string root, int action, Label status)
        {
            running = true;
            try
            {
                var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    "/d /s /c \"\"%ZAPRET_TORI_SERVICE_FILE%\" admin\"")
                {
                    WorkingDirectory = root, CreateNoWindow = true, UseShellExecute = false,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.GetEncoding(437), StandardErrorEncoding = Encoding.GetEncoding(437)
                };
                info.EnvironmentVariables["ZAPRET_TORI_SERVICE_FILE"] = Path.Combine(root, "service.bat");
                info.EnvironmentVariables["ZAPRET_TORI_SERVICE_ACTION"] = action.ToString(CultureInfo.InvariantCulture);
                using (process = Process.Start(info))
                {
                    input.Focus();
                    await Task.WhenAll(CopyOutput(process.StandardOutput), CopyOutput(process.StandardError),
                        Task.Run(() => process.WaitForExit()));
                    if (!closing)
                        status.Text = process.ExitCode == 0 ? "Команда завершена. Результат ниже." :
                            $"Команда завершилась с ошибкой. Код: {process.ExitCode}.";
                }
            }
            catch (Exception error) when (error is Win32Exception || error is IOException || error is InvalidOperationException)
            {
                if (!closing)
                {
                    status.Text = "Ошибка при выполнении команды";
                    output.AppendText(error.Message);
                }
            }
            finally
            {
                running = false;
                process = null;
                if (!closing)
                {
                    input.Enabled = false;
                    send.Text = "Закрыть";
                    AcceptButton = null;
                }
            }
        }

        private async Task CopyOutput(StreamReader reader)
        {
            var buffer = new char[1024];
            int length;
            while ((length = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
            {
                if (!closing)
                    output.AppendText(FormatOutput(new string(buffer, 0, length)));
            }
        }

        private void StopCommand()
        {
            if (process == null || process.HasExited)
                return;

            try
            {
                var stop = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                    $"/pid {process.Id} /t /f")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process.Start(stop)?.Dispose();
            }
            catch (Win32Exception)
            {
                // Closing stdin also releases a command that is waiting for input.
            }
            finally
            {
                try
                {
                    process.StandardInput.Close();
                }
                catch (IOException)
                {
                    // The command may have exited while the window was closing.
                }
            }
        }

        private static string FormatOutput(string chunk)
        {
            string text = Regex.Replace(chunk, @"\x1B\[[0-?]*[ -/]*[@-~]", "");
            // Some commands use bare LF, while cls leaves a form-feed in redirected output.
            return text.Replace("\r", "").Replace("\f", "\n\n");
        }
    }
}
