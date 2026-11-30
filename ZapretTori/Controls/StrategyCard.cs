using System;
using System.Drawing;
using System.Windows.Forms;
using ZapretTori.Models;

namespace ZapretTori.Controls
{
    public sealed class StrategyCard : Panel
    {
        private readonly Button toggle;
        private readonly Button check;
        private readonly Label result;

        public Strategy Strategy { get; }
        public event EventHandler ToggleRequested;
        public event EventHandler CheckRequested;

        public StrategyCard(Strategy strategy)
        {
            Strategy = strategy;
            Size = new Size(252, 139);
            Margin = new Padding(0, 0, 12, 12);
            BackColor = Color.FromArgb(32, 35, 51);

            var title = new Label
            {
                Text = strategy.DisplayName,
                Font = new Font("Segoe UI", 11, FontStyle.Bold),
                Location = new Point(14, 10),
                Size = new Size(223, 25),
                AutoEllipsis = true
            };
            result = new Label
            {
                ForeColor = Color.FromArgb(187, 198, 222),
                Location = new Point(14, 39),
                Size = new Size(223, 47),
                Text = "Проверка ещё не запускалась"
            };
            toggle = MakeButton("Запустить", 14, Color.FromArgb(69, 61, 147));
            check = MakeButton("Проверить", 127, Color.FromArgb(50, 54, 78));
            toggle.Click += (sender, args) => ToggleRequested?.Invoke(this, EventArgs.Empty);
            check.Click += (sender, args) => CheckRequested?.Invoke(this, EventArgs.Empty);
            Controls.AddRange(new Control[] { title, result, toggle, check });
        }

        private static Button MakeButton(string text, int left, Color background)
        {
            var button = new Button
            {
                Text = text, Location = new Point(left, 94), Size = new Size(108, 31),
                FlatStyle = FlatStyle.Flat, BackColor = background, Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        public void SetState(bool active, bool busy)
        {
            toggle.Text = active ? "Остановить" : "Запустить";
            toggle.Enabled = check.Enabled = !busy;
        }

        public void ShowResult(string text) => result.Text = text;
    }
}
