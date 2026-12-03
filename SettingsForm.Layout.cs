using System.Drawing.Drawing2D;

namespace VpnOnFocus;

internal sealed partial class SettingsForm
{
    private static readonly bool HighContrast = SystemInformation.HighContrast;
    private static readonly Color Canvas = HighContrast ? SystemColors.Control : Color.FromArgb(244, 246, 251);
    private static readonly Color Surface = HighContrast ? SystemColors.Window : Color.White;
    private static readonly Color Ink = HighContrast ? SystemColors.WindowText : Color.FromArgb(24, 34, 55);
    private static readonly Color SecondaryText = HighContrast ? SystemColors.WindowText : Color.FromArgb(77, 89, 113);
    private static readonly Color Line = HighContrast ? SystemColors.WindowText : Color.FromArgb(219, 225, 238);
    private static readonly Color Soft = HighContrast ? SystemColors.Window : Color.FromArgb(247, 248, 252);
    private static readonly Color Accent = HighContrast ? SystemColors.Highlight : Color.FromArgb(74, 62, 207);
    private static readonly Color AccentText = HighContrast ? SystemColors.HighlightText : Color.White;
    private static readonly Color Selection = HighContrast ? SystemColors.Highlight : Color.FromArgb(237, 235, 255);
    private static readonly Color SelectedText = HighContrast ? SystemColors.HighlightText : Color.FromArgb(56, 44, 170);
    private static readonly Color ErrorText = HighContrast ? SystemColors.WindowText : Color.FromArgb(165, 40, 55);

    private readonly List<Font> _fonts = new();

    private void BuildLayout()
    {
        SuspendLayout();
        Text = "VpnOnFocus";
        Icon = SystemIcons.Application;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(800, 610);
        MinimumSize = new Size(670, 535);
        Font = MakeFont(10);
        ForeColor = Ink;
        BackColor = Canvas;

        var layout = Stack(4, fillRow: 2);
        layout.Padding = new Padding(24, 22, 24, 16);
        layout.Controls.Add(CreateHeader(), 0, 0);
        layout.Controls.Add(CreateClientCard(), 0, 1);
        layout.Controls.Add(CreateRulesCard(), 0, 2);
        layout.Controls.Add(CreateFooter(), 0, 3);
        Controls.Add(layout);
        ResumeLayout(performLayout: true);
    }

    private Control CreateHeader()
    {
        var header = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        header.Margin = new Padding(0, 0, 0, 17);
        var mark = new Panel { Size = new Size(42, 42), Margin = new Padding(0, 0, 12, 0) };
        mark.Paint += (_, e) => DrawMark(e.Graphics, mark.ClientSize);
        var title = TextLabel("Настройки VPN", MakeFont(22, FontStyle.Bold));
        title.Margin = new Padding(0, 2, 0, 0);
        header.Controls.AddRange([mark, title]);
        return header;
    }

    private Control CreateClientCard()
    {
        var card = new Card { AutoSize = true, ColumnCount = 3, RowCount = 2 };
        card.Margin = new Padding(0, 0, 0, 14);
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var fieldFont = MakeFont(10, FontStyle.Bold);
        var clientLabel = TextLabel("VPN-клиент", fieldFont);
        clientLabel.BackColor = Surface;
        clientLabel.Margin = new Padding(0, 0, 16, 0);
        ConfigurePicker(_client, "VPN-клиент", new Padding(0, 0, 20, 0));
        _client.Items.AddRange(["Happ", "VPN Windows"]);

        _profileLabel.Text = "Профиль Windows";
        _profileLabel.Font = fieldFont;
        _profileLabel.BackColor = Surface;
        _profileLabel.AutoSize = true;
        _profileLabel.Anchor = AnchorStyles.Left;
        _profileLabel.Margin = new Padding(0, 10, 16, 0);
        ConfigurePicker(_profiles, "Профиль VPN Windows", new Padding(0, 10, 20, 0));

        _startWithWindows.Text = "Запускать при входе в Windows";
        _startWithWindows.AutoSize = true;
        _startWithWindows.Anchor = AnchorStyles.Left;
        _startWithWindows.Margin = Padding.Empty;
        _startWithWindows.BackColor = Surface;
        _startWithWindows.Cursor = Cursors.Hand;
        card.Controls.Add(clientLabel, 0, 0);
        card.Controls.Add(_client, 1, 0);
        card.Controls.Add(_startWithWindows, 2, 0);
        card.Controls.Add(_profileLabel, 0, 1);
        card.Controls.Add(_profiles, 1, 1);
        return card;
    }

    private Control CreateRulesCard()
    {
        var card = new Card { ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = TextLabel("Правила VPN", MakeFont(14, FontStyle.Bold));
        title.BackColor = Surface;
        title.Margin = new Padding(0, 0, 0, 10);
        card.Controls.Add(title, 0, 0);

        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, BackColor = Surface,
            Margin = new Padding(0, 0, 0, 12)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var navigation = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = Padding.Empty
        };
        var tabFont = MakeFont(10, FontStyle.Bold);
        ConfigureTab(_appsTab, "Приложения", tabFont);
        ConfigureTab(_sitesTab, "Сайты", tabFont);
        navigation.Controls.AddRange([_appsTab, _sitesTab]);
        bar.Controls.Add(navigation, 0, 0);
        ConfigureAppTools();
        bar.Controls.Add(_appTools, 1, 0);
        card.Controls.Add(bar, 0, 1);

        var pages = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Surface };
        _appPage.Dock = _sitePage.Dock = DockStyle.Fill;
        _appPage.AccessibleName = "Правила для приложений";
        _sitePage.AccessibleName = "Правила для сайтов";
        ConfigureGrid();
        _appPage.Controls.Add(Frame(_apps, Padding.Empty, Padding.Empty, Surface));
        _sitePage.Controls.Add(CreateSitePage());
        pages.Controls.AddRange([_sitePage, _appPage]);
        card.Controls.Add(pages, 0, 2);

        _appsTab.CheckedChanged += (_, _) => UpdateRulePage();
        _sitesTab.CheckedChanged += (_, _) => UpdateRulePage();
        _appsTab.Checked = true;
        return card;
    }

    private void UpdateRulePage()
    {
        _appPage.Visible = _appsTab.Checked;
        _appTools.Visible = _appsTab.Checked;
        _sitePage.Visible = _sitesTab.Checked;
        StyleTab(_appsTab);
        StyleTab(_sitesTab);
    }

    private void ConfigureAppTools()
    {
        _appTools.Dock = DockStyle.Fill;
        _appTools.AutoSize = true;
        _appTools.WrapContents = false;
        _appTools.Margin = Padding.Empty;
        var refresh = CreateButton("Обновить");
        refresh.Click += (_, _) => RefreshApplications();
        _hints.SetToolTip(refresh, "Показать приложения, которые сейчас открыты");
        var browse = CreateButton("Добавить .exe…");
        browse.Margin = Padding.Empty;
        browse.Click += (_, _) => BrowseExecutable();
        _appTools.Controls.AddRange([refresh, browse]);
    }

    private void ConfigureGrid()
    {
        _apps.AccessibleName = "Действия VPN для приложений";
        _apps.Dock = DockStyle.Fill;
        _apps.Margin = Padding.Empty;
        _apps.BackgroundColor = Surface;
        _apps.BorderStyle = BorderStyle.None;
        _apps.GridColor = Line;
        _apps.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        _apps.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        _apps.EnableHeadersVisualStyles = false;
        _apps.AllowUserToAddRows = false;
        _apps.AllowUserToDeleteRows = false;
        _apps.AllowUserToResizeRows = false;
        _apps.AllowUserToResizeColumns = false;
        _apps.RowHeadersVisible = false;
        _apps.MultiSelect = false;
        _apps.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _apps.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _apps.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
        _apps.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        _apps.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Surface, ForeColor = Ink, SelectionBackColor = Selection, SelectionForeColor = SelectedText,
            Padding = new Padding(9, 7, 9, 7), WrapMode = DataGridViewTriState.False
        };
        _apps.AlternatingRowsDefaultCellStyle.BackColor = Soft;
        _apps.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Soft, ForeColor = SecondaryText, SelectionBackColor = Soft, SelectionForeColor = SecondaryText,
            Padding = new Padding(9, 8, 9, 8), Font = MakeFont(10, FontStyle.Bold), WrapMode = DataGridViewTriState.False
        };

        _apps.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Приложение", FillWeight = 53, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _apps.Columns.Add(CreateActionColumn("Подключать VPN"));
        _apps.Columns.Add(CreateActionColumn("Отключать VPN"));
    }

    private static DataGridViewCheckBoxColumn CreateActionColumn(string title)
    {
        var column = new DataGridViewCheckBoxColumn
        {
            HeaderText = title, FillWeight = 23.5f, FlatStyle = FlatStyle.Standard,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        return column;
    }

    private Control CreateSitePage()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var hint = TextLabel("Один домен или ссылка на строку. Поддомены включены.");
        hint.ForeColor = SecondaryText;
        hint.Margin = new Padding(0, 0, 0, 14);
        layout.Controls.Add(hint, 0, 0);
        layout.SetColumnSpan(hint, 2);

        var labelFont = MakeFont(10, FontStyle.Bold);
        var connectLabel = TextLabel("Подключать VPN", labelFont);
        var disconnectLabel = TextLabel("Отключать VPN", labelFont);
        connectLabel.Margin = disconnectLabel.Margin = new Padding(0, 0, 0, 6);
        layout.Controls.Add(connectLabel, 0, 1);
        layout.Controls.Add(disconnectLabel, 1, 1);

        ConfigureSiteInput(_connectDomains, "Сайты для включения VPN");
        ConfigureSiteInput(_disconnectDomains, "Сайты для отключения VPN");
        layout.Controls.Add(Frame(_connectDomains, new Padding(0, 0, 7, 0), new Padding(8), Soft), 0, 2);
        layout.Controls.Add(Frame(_disconnectDomains, new Padding(7, 0, 0, 0), new Padding(8), Soft), 1, 2);
        return layout;
    }

    private Control CreateFooter()
    {
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 1 };
        footer.Margin = new Padding(0, 12, 0, 0);
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _statusMarker.Text = "●";
        _statusMarker.AutoSize = true;
        _statusMarker.Anchor = AnchorStyles.Left;
        _statusMarker.ForeColor = Accent;
        _statusMarker.Margin = new Padding(1, 0, 6, 0);
        _status.Dock = DockStyle.Fill;
        _status.AutoEllipsis = true;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.ForeColor = SecondaryText;
        _status.AccessibleName = "Состояние мониторинга";

        var save = CreateButton("Сохранить", primary: true);
        save.Font = MakeFont(10, FontStyle.Bold);
        save.Anchor = AnchorStyles.Right;
        save.Margin = Padding.Empty;
        save.Click += (_, _) => Save();
        _hints.SetToolTip(save, "Сохранить настройки (Ctrl+S)");

        footer.Controls.Add(_statusMarker, 0, 0);
        footer.Controls.Add(_status, 1, 0);
        footer.Controls.Add(save, 2, 0);
        return footer;
    }

    private Font MakeFont(float points, FontStyle style = FontStyle.Regular)
    {
        var font = new Font("Segoe UI", points, style);
        _fonts.Add(font);
        return font;
    }

    private static TableLayoutPanel Stack(int rows, int fillRow)
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var row = 0; row < rows; row++)
            layout.RowStyles.Add(row == fillRow ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));

        return layout;
    }

    private static Label TextLabel(string text, Font? font = null) => new()
    {
        Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Font = font, ForeColor = Ink
    };

    private static void ConfigurePicker(ComboBox picker, string name, Padding margin)
    {
        picker.AccessibleName = name;
        picker.Dock = DockStyle.Fill;
        picker.Margin = margin;
        picker.DropDownStyle = ComboBoxStyle.DropDownList;
        picker.FlatStyle = FlatStyle.Standard;
        picker.BackColor = Surface;
        picker.ForeColor = Ink;
    }

    private static Button CreateButton(string text, bool primary = false)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Cursor = Cursors.Hand, FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : Surface, ForeColor = primary ? AccentText : Ink,
            MinimumSize = new Size(primary ? 134 : 0, primary ? 40 : 33),
            Padding = new Padding(12, 2, 12, 2), Margin = new Padding(0, 0, 8, 0)
        };
        button.FlatAppearance.BorderColor = primary ? Accent : Line;
        if (!HighContrast)
        {
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(60, 49, 178) : Soft;
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(52, 42, 161) : Selection;
        }

        return button;
    }

    private static void ConfigureTab(RadioButton radio, string text, Font font)
    {
        radio.Text = text;
        radio.Font = font;
        radio.Appearance = Appearance.Button;
        radio.AutoSize = true;
        radio.Cursor = Cursors.Hand;
        radio.FlatStyle = FlatStyle.Flat;
        radio.TextAlign = ContentAlignment.MiddleCenter;
        radio.MinimumSize = new Size(84, 34);
        radio.Padding = new Padding(11, 0, 11, 0);
        radio.Margin = new Padding(0, 0, 6, 0);
        radio.FlatAppearance.CheckedBackColor = Selection;
        radio.FlatAppearance.MouseOverBackColor = HighContrast ? Selection : Soft;
        radio.FlatAppearance.MouseDownBackColor = Selection;
    }

    private static void StyleTab(RadioButton radio)
    {
        radio.BackColor = radio.Checked ? Selection : Surface;
        radio.ForeColor = radio.Checked ? SelectedText : SecondaryText;
        radio.FlatAppearance.BorderColor = radio.Checked ? Accent : Line;
    }

    private static void ConfigureSiteInput(TextBox input, string name)
    {
        input.AccessibleName = name;
        input.Dock = DockStyle.Fill;
        input.Multiline = true;
        input.ScrollBars = ScrollBars.Vertical;
        input.BorderStyle = BorderStyle.None;
        input.BackColor = Soft;
        input.ForeColor = Ink;
    }

    private static Panel Frame(Control content, Padding margin, Padding padding, Color background)
    {
        var frame = new Panel { Dock = DockStyle.Fill, BackColor = Line, Margin = margin, Padding = new Padding(1) };
        var interior = new Panel { Dock = DockStyle.Fill, BackColor = background, Padding = padding };
        interior.Controls.Add(content);
        frame.Controls.Add(interior);
        return frame;
    }

    private static void DrawMark(Graphics graphics, Size size)
    {
        var saved = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.ScaleTransform(size.Width / 42f, size.Height / 42f);
        using var tile = RoundedRectangle(new Rectangle(0, 0, 41, 41), 11);
        using var accent = new SolidBrush(Accent);
        graphics.FillPath(accent, tile);

        using var shield = new Pen(AccentText, 1.8f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        Point[] outline = [new(21, 10), new(30, 14), new(29, 22), new(26, 28), new(21, 32),
            new(16, 28), new(13, 22), new(12, 14)];
        Point[] check = [new(17, 21), new(20, 24), new(25, 18)];
        graphics.DrawPolygon(shield, outline);
        graphics.DrawLines(shield, check);
        graphics.Restore(saved);
    }

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class Card : TableLayoutPanel
    {
        public Card()
        {
            Dock = DockStyle.Fill;
            Padding = new Padding(16);
            BackColor = Canvas;
            DoubleBuffered = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (ClientSize.Width < 2 || ClientSize.Height < 2)
                return;

            var saved = e.Graphics.Save();
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var outline = RoundedRectangle(new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1),
                LogicalToDeviceUnits(12));
            using var fill = new SolidBrush(Surface);
            using var border = new Pen(Line);
            e.Graphics.FillPath(fill, outline);
            e.Graphics.DrawPath(border, outline);
            e.Graphics.Restore(saved);
        }
    }
}
