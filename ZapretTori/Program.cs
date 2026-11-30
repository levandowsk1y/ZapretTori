using System;
using System.Windows.Forms;
using System.IO;
using ZapretTori.Services;

namespace ZapretTori
{
    public static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (args.Length == 2 && args[0] == "--service-action" && int.TryParse(args[1], out int action)
                    && MainForm.IsElevated() && ServiceMenuForm.IsCommand(action))
                {
                    Application.Run(new ServiceCommandForm(StrategyService.FindRoot(), action));
                    return;
                }
                Application.Run(new MainForm(args));
            }
            catch (IOException error)
            {
                MessageBox.Show(error.Message, "ZapretTori", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}

