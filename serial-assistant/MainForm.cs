using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Windows.Forms;

namespace SerialAssistant
{
    internal sealed class MainForm : Form
    {
        private const int LogoSize = 32;
        private const int DefaultReceiveGapMs = 20;
        internal static readonly Color Background = Color.FromArgb(23, 22, 25);
        private static readonly Color Surface = Color.FromArgb(39, 37, 40);
        internal static readonly Color Input = Color.FromArgb(27, 25, 28);
        internal static readonly Color Border = Color.FromArgb(81, 71, 69);
        internal static readonly Color Foreground = Color.FromArgb(244, 238, 232);
        internal static readonly Color Muted = Color.FromArgb(190, 176, 168);
        internal static readonly Color Accent = Color.FromArgb(255, 196, 120);
        private static readonly Color Transmit = Color.FromArgb(205, 176, 240);
        internal static readonly Color Warning = Color.FromArgb(255, 160, 152);
        private static readonly Color ToggleSelected = Color.FromArgb(68, 53, 44);
        private static readonly Color InactiveSurface = Color.FromArgb(53, 48, 51);
        private static readonly Color InactiveText = Color.FromArgb(201, 191, 185);
        internal static readonly Font BodyFont = new Font("Microsoft YaHei UI", 10F);
        internal static readonly Font HeadingFont = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold);
        internal static readonly Font MonoFont = new Font("Consolas", 11F);

        private readonly SerialConnection connection = new SerialConnection();
        private readonly ConcurrentQueue<LogEntry> pending = new ConcurrentQueue<LogEntry>();
        private readonly object receiveQueueGate = new object();
        private readonly Timer logTimer = new Timer { Interval = 35 };
        private readonly Timer sendTimer = new Timer { Interval = 1000 };
        private readonly TxPresetStore presetStore = new TxPresetStore();
        private readonly ToolTip toolTip = new ToolTip();
        private readonly Encoding[] encodings =
        {
            new UTF8Encoding(false), Encoding.GetEncoding(936), Encoding.GetEncoding(54936), Encoding.ASCII
        };

        private readonly ComboBox portBox = Combo("端口", false, new object[0], -1);
        private readonly ComboBox baudBox = Combo("波特率", true,
            new object[] { "1200", "2400", "4800", "9600", "14400", "19200", "38400", "57600", "115200", "230400", "460800", "921600", "1000000", "2000000" }, 8);
        private readonly ComboBox dataBitsBox = Combo("数据位", false, new object[] { 5, 6, 7, 8 }, 3);
        private readonly ComboBox parityBox = Combo("校验位", false,
            new object[] { "无 (None)", "奇 (Odd)", "偶 (Even)", "标记 (Mark)", "空格 (Space)" }, 0);
        private readonly ComboBox stopBitsBox = Combo("停止位", false, new object[] { "1", "1.5", "2" }, 0);
        private readonly ComboBox handshakeBox = Combo("流控", false,
            new object[] { "无", "XON/XOFF", "RTS/CTS", "RTS/CTS + XON/XOFF" }, 0);
        private readonly ComboBox encodingBox = Combo("文本编码", false, new object[] { "UTF-8", "GBK", "GB18030", "ASCII" }, 0);
        private readonly Button refreshButton = ButtonFor("刷新", 59, false);
        private readonly Button connectionButton = ButtonFor("打开串口", 0, true);
        private readonly Button sendButton = ButtonFor("发送", 102, true);
        private readonly CheckBox timestampBox = Toggle("时间戳", 75, true);
        private readonly CheckBox receiveHexBox = Toggle("HEX 接收", 96, false);
        private readonly CheckBox receiveFrameBox = Toggle("间隔分帧", 98, false);
        private readonly CheckBox scrollBox = Toggle("自动滚动", 91, true);
        private readonly CheckBox sendHexBox = Toggle("HEX 发送", 96, false);
        private readonly CheckBox crlfBox = Toggle("追加 CRLF", 112, false);
        private readonly CheckBox autoSendBox = Toggle("定时发送", 91, false);
        private readonly NumericUpDown intervalBox = new NumericUpDown();
        private readonly NumericUpDown receiveGapBox = new NumericUpDown();
        private readonly SerialLogView log = new SerialLogView();
        private readonly TextBox sendInput = new TextBox();
        private readonly Panel presetList = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        private readonly Label presetEmpty = LabelFor("点击「管理」添加指令", BodyFont, Muted);
        private readonly Label connectionStatus = LabelFor("已断开", BodyFont, Muted);
        private readonly Label status = LabelFor("", BodyFont, Muted);
        private readonly Label receiveCount = LabelFor("RX  0 B", MonoFont, Accent);
        private readonly Label sendCount = LabelFor("TX  0 B", MonoFont, Transmit);

        private readonly Icon applicationIcon;
        private readonly Bitmap logoImage;
        private readonly SerialReceiveDecoder receiveDecoder;
        private readonly ReceiveFramer receiveFramer;
        private Encoding receiveEncoding;
        private bool receiveHex;
        private bool receiveFraming;
        private int receiveGapMs = DefaultReceiveGapMs;
        private IList<TxPreset> txPresets = new List<TxPreset>();
        private TableLayoutPanel presetRows;
        private long receivedBytes;
        private long sentBytes;

        public MainForm()
        {
            receiveEncoding = encodings[0];
            receiveDecoder = new SerialReceiveDecoder(receiveEncoding);
            receiveFramer = new ReceiveFramer(AppendReceiveFrame);
            using (Stream iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("SerialAssistant.AppIcon"))
                applicationIcon = new Icon(iconStream, SystemInformation.IconSize);
            Icon = applicationIcon;
            using (var logoIcon = new Icon(applicationIcon, LogoSize, LogoSize))
                logoImage = logoIcon.ToBitmap();

            Text = "串口助手";
            Font = BodyFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            BackColor = Background;
            ForeColor = Foreground;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1136, 728);
            MinimumSize = new Size(960, 645);
            handshakeBox.DropDownWidth = 188;

            SuspendLayout();
            BuildLayout();
            WireEvents();
            RefreshPorts();
            ReloadPresets();
            UpdateConnectionControls();
            logTimer.Start();
            ResumeLayout(true);
        }

        private void BuildLayout()
        {
            var root = Grid(1, 2);
            root.Padding = new Padding(22, 14, 22, 0);
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            Controls.Add(root);

            var workspace = Grid(3, 1);
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 263));
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 14));
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            workspace.Controls.Add(BuildSettings(), 0, 0);
            var monitor = Grid(1, 3);
            monitor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            monitor.RowStyles.Add(new RowStyle(SizeType.Absolute, 14));
            monitor.RowStyles.Add(new RowStyle(SizeType.Absolute, 212));
            monitor.Controls.Add(BuildLog(), 0, 0);
            var sendArea = Grid(3, 1);
            sendArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            sendArea.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 14));
            sendArea.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
            sendArea.Controls.Add(BuildComposer(), 0, 0);
            sendArea.Controls.Add(BuildPresetPanel(), 2, 0);
            monitor.Controls.Add(sendArea, 0, 2);
            workspace.Controls.Add(monitor, 2, 0);
            root.Controls.Add(workspace, 0, 0);

            var footer = Grid(2, 1);
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var counters = Bar(FlowDirection.LeftToRight);
            counters.Dock = DockStyle.Fill;
            counters.AutoSize = true;
            var resetCountsButton = ButtonFor("计数清零", 96, false);
            resetCountsButton.Margin = new Padding(18, 6, 0, 0);
            resetCountsButton.Click += delegate
            {
                DrainLog(PendingCountSnapshot());
                ResetCounts();
            };
            counters.Controls.Add(resetCountsButton);
            foreach (var counter in new[] { receiveCount, sendCount })
            {
                counter.AutoSize = true;
                counter.Dock = DockStyle.None;
                counter.Margin = new Padding(18, 12, 0, 0);
                counters.Controls.Add(counter);
            }
            status.AutoEllipsis = true;
            footer.Controls.Add(status, 0, 0);
            footer.Controls.Add(counters, 1, 0);
            root.Controls.Add(footer, 0, 1);
        }

        private Control BuildSettings()
        {
            var panel = Card(1, 8);
            foreach (var height in new[] { 39, 66, 66, 66, 66, 66, 49 })
                panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var heading = Grid(2, 1);
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LogoSize + 10));
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var logo = new PictureBox
            {
                Image = logoImage, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(LogoSize, LogoSize),
                Anchor = AnchorStyles.Left, Margin = Padding.Empty
            };
            heading.Controls.Add(logo, 0, 0);
            heading.Controls.Add(LabelFor("串口配置", HeadingFont, Foreground), 1, 0);
            panel.Controls.Add(heading, 0, 0);

            var portPicker = Grid(2, 1);
            portPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            portPicker.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));
            portPicker.Controls.Add(portBox, 0, 0);
            refreshButton.Dock = DockStyle.Fill;
            refreshButton.Margin = new Padding(7, 0, 0, 0);
            portPicker.Controls.Add(refreshButton, 1, 0);
            panel.Controls.Add(Field("端口 (COM)", portPicker), 0, 1);
            panel.Controls.Add(Field("波特率 (bps)", baudBox), 0, 2);
            panel.Controls.Add(FieldPair("数据位", dataBitsBox, "校验位", parityBox), 0, 3);
            panel.Controls.Add(FieldPair("停止位", stopBitsBox, "流控", handshakeBox), 0, 4);
            panel.Controls.Add(Field("文本编码", encodingBox), 0, 5);
            connectionButton.Dock = DockStyle.Fill;
            connectionButton.Margin = new Padding(0, 8, 0, 0);
            panel.Controls.Add(connectionButton, 0, 6);
            return panel;
        }

        private Control BuildLog()
        {
            var panel = Card(1, 3);
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var clearButton = ButtonFor("清空", 55, false);
            clearButton.Click += delegate
            {
                DrainLog(PendingCountSnapshot());
                receiveFramer.Clear();
                receiveDecoder.Reset(receiveEncoding);
                log.Clear();
                ResetCounts();
            };
            var saveButton = ButtonFor("保存日志", 96, false);
            saveButton.Click += SaveLog;
            toolTip.SetToolTip(scrollBox, "向上翻看时暂停跟随。滚回底部或重新开启自动滚动即可继续跟随。");
            panel.Controls.Add(SectionHeader("收发记录", timestampBox, receiveHexBox, scrollBox, clearButton, saveButton), 0, 0);
            var framingRow = Grid(2, 1);
            framingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            framingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 290));
            framingRow.Controls.Add(BuildReceiveFramingOptions(), 0, 0);
            connectionStatus.TextAlign = ContentAlignment.MiddleRight;
            connectionStatus.AutoEllipsis = true;
            connectionStatus.Margin = new Padding(0, 0, 0, 9);
            framingRow.Controls.Add(connectionStatus, 1, 0);
            panel.Controls.Add(framingRow, 0, 1);
            log.AccessibleName = "收发记录";
            panel.Controls.Add(EditorFrame(log), 0, 2);
            return panel;
        }

        private Control BuildReceiveFramingOptions()
        {
            var options = Bar(FlowDirection.LeftToRight);
            receiveFrameBox.Margin = new Padding(0, 0, 13, 0);
            options.Controls.Add(receiveFrameBox);
            var caption = LabelFor("帧间隔", BodyFont, Muted);
            caption.Dock = DockStyle.None;
            caption.AutoSize = true;
            caption.Margin = new Padding(0, 6, 6, 0);
            options.Controls.Add(caption);
            receiveGapBox.AccessibleName = "接收帧间隔（毫秒）";
            receiveGapBox.Minimum = 1;
            receiveGapBox.Maximum = 60000;
            receiveGapBox.Value = DefaultReceiveGapMs;
            receiveGapBox.Width = 76;
            receiveGapBox.Margin = new Padding(0, 3, 7, 0);
            receiveGapBox.BackColor = Input;
            receiveGapBox.ForeColor = Foreground;
            options.Controls.Add(receiveGapBox);
            var unit = LabelFor("ms", MonoFont, Muted);
            unit.Dock = DockStyle.None;
            unit.AutoSize = true;
            unit.Margin = new Padding(0, 5, 0, 0);
            options.Controls.Add(unit);
            toolTip.SetToolTip(receiveFrameBox, "接收空闲达到设定的帧间隔时，结束当前帧。");
            toolTip.SetToolTip(receiveGapBox, "接收分帧使用的空闲时间，单位为毫秒。");
            return options;
        }

        private Control BuildComposer()
        {
            var panel = Card(1, 3);
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            panel.Controls.Add(SectionHeader("发送数据", sendHexBox, crlfBox), 0, 0);

            sendInput.Multiline = true;
            sendInput.AcceptsReturn = true;
            sendInput.ScrollBars = ScrollBars.Vertical;
            sendInput.BorderStyle = BorderStyle.None;
            sendInput.BackColor = Input;
            sendInput.ForeColor = Foreground;
            sendInput.Font = MonoFont;
            sendInput.AccessibleName = "发送内容";
            panel.Controls.Add(EditorFrame(sendInput), 0, 1);

            var toolbar = Grid(2, 1);
            toolbar.Padding = new Padding(0, 12, 0, 0);
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 102));
            var timing = Bar(FlowDirection.LeftToRight);
            autoSendBox.Margin = new Padding(0, 0, 8, 0);
            timing.Controls.Add(autoSendBox);
            intervalBox.Minimum = 20;
            intervalBox.Maximum = 600000;
            intervalBox.Value = 1000;
            intervalBox.Width = 74;
            intervalBox.Margin = new Padding(0, 2, 0, 0);
            intervalBox.BackColor = Input;
            intervalBox.ForeColor = Foreground;
            intervalBox.AccessibleName = "定时发送间隔（毫秒）";
            timing.Controls.Add(intervalBox);
            var milliseconds = LabelFor("ms", MonoFont, Muted);
            milliseconds.Dock = DockStyle.None;
            milliseconds.AutoSize = true;
            milliseconds.Margin = new Padding(7, 6, 0, 0);
            timing.Controls.Add(milliseconds);
            sendButton.Dock = DockStyle.Fill;
            sendButton.Margin = Padding.Empty;
            toolTip.SetToolTip(sendButton, "发送 (Ctrl + Enter)");
            toolbar.Controls.Add(timing, 0, 0);
            toolbar.Controls.Add(sendButton, 1, 0);
            panel.Controls.Add(toolbar, 0, 2);
            return panel;
        }

        private Control BuildPresetPanel()
        {
            var panel = Card(1, 2);
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var manageButton = ButtonFor("管理", 58, false);
            manageButton.AccessibleName = "管理 TX 指令";
            manageButton.Click += OpenPresetManager;
            panel.Controls.Add(SectionHeader("TX 指令", manageButton), 0, 0);
            presetList.AccessibleName = "预设 TX 指令";
            presetEmpty.TextAlign = ContentAlignment.MiddleCenter;
            presetList.Controls.Add(presetEmpty);
            panel.Controls.Add(EditorFrame(presetList), 0, 1);
            return panel;
        }

        private bool ReloadPresets()
        {
            try
            {
                txPresets = presetStore.Load();
            }
            catch (Exception ex)
            {
                presetEmpty.Text = "指令读取失败";
                ReportError("读取 TX 指令失败：" + ex.Message);
                return false;
            }

            RebuildPresetButtons();
            return true;
        }

        private void OpenPresetManager(object sender, EventArgs e)
        {
            if (!ReloadPresets())
                return;

            using (var dialog = new TxPresetDialog(txPresets, SelectedEncoding.CodePage, SavePresets))
                dialog.ShowDialog(this);
        }

        private void SavePresets(IList<TxPreset> presets)
        {
            presetStore.Save(presets);
            txPresets = presets;
            RebuildPresetButtons();
        }

        private void RebuildPresetButtons()
        {
            if (presetRows != null)
            {
                foreach (Control control in presetRows.Controls)
                    toolTip.SetToolTip(control, null);
                presetRows.Dispose();
                presetRows = null;
            }

            presetEmpty.Text = "点击「管理」添加指令";
            presetEmpty.Visible = txPresets.Count == 0;
            if (txPresets.Count == 0)
                return;

            int rowHeight = BodyFont.Height + 21;
            presetRows = Grid(1, txPresets.Count);
            presetRows.Dock = DockStyle.Top;
            presetRows.Height = txPresets.Count * rowHeight;
            presetRows.RowStyles.Clear();
            presetRows.Enabled = connection.IsOpen;
            for (int index = 0; index < txPresets.Count; index++)
            {
                TxPreset preset = txPresets[index];
                var button = ButtonFor(preset.Name, 0, false);
                button.AutoEllipsis = true;
                button.UseMnemonic = false;
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.Padding = new Padding(7, 0, 4, 0);
                button.Margin = new Padding(0, 0, 0, 5);
                button.Dock = DockStyle.Fill;
                button.Click += delegate
                {
                    SendPayload(preset.Payload, preset.Hexadecimal, preset.AppendCrLf,
                        Encoding.GetEncoding(preset.CodePage), preset.Name);
                };
                toolTip.SetToolTip(button, preset.Name);
                presetRows.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));
                presetRows.Controls.Add(button, 0, index);
            }
            presetList.Controls.Add(presetRows);
        }

        private void WireEvents()
        {
            refreshButton.Click += delegate { RefreshPorts(); };
            portBox.SelectedIndexChanged += delegate { UpdateConnectionControls(); };
            connectionButton.Click += delegate { ToggleConnection(); };
            receiveHexBox.CheckedChanged += delegate { ApplyReceiveOptions(); };
            encodingBox.SelectedIndexChanged += delegate { ApplyReceiveOptions(); };
            receiveFrameBox.CheckedChanged += delegate { ApplyReceiveOptions(); };
            receiveGapBox.ValueChanged += delegate { ApplyReceiveOptions(); };
            scrollBox.CheckedChanged += delegate { log.AutoScrollEnabled = scrollBox.Checked; };
            sendButton.Click += delegate { SendCurrent(); };
            sendInput.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    SendCurrent();
                }
            };
            autoSendBox.CheckedChanged += delegate
            {
                if (autoSendBox.Checked && BuildSendPayload(sendInput.Text, sendHexBox.Checked, crlfBox.Checked, SelectedEncoding) == null)
                {
                    autoSendBox.Checked = false;
                    return;
                }
                sendTimer.Enabled = autoSendBox.Checked && connection.IsOpen;
                sendInput.ReadOnly = sendTimer.Enabled;
                sendHexBox.Enabled = !sendTimer.Enabled;
                crlfBox.Enabled = !sendTimer.Enabled;
                encodingBox.Enabled = !sendTimer.Enabled;
            };
            intervalBox.ValueChanged += delegate { sendTimer.Interval = Decimal.ToInt32(intervalBox.Value); };
            sendTimer.Tick += delegate { if (!SendCurrent()) autoSendBox.Checked = false; };
            logTimer.Tick += delegate { DrainLog(100); };
            connection.DataReceived += delegate(DateTime timestamp, byte[] bytes)
            {
                lock (receiveQueueGate)
                    pending.Enqueue(new LogEntry { Time = timestamp, ArrivalTicks = Stopwatch.GetTimestamp(), Bytes = bytes });
            };
            connection.ErrorReceived += delegate(string message)
            {
                pending.Enqueue(new LogEntry { Time = DateTime.Now, Text = message });
            };
        }

        private Encoding SelectedEncoding { get { return encodings[encodingBox.SelectedIndex]; } }

        private void ApplyReceiveOptions()
        {
            Encoding encoding = SelectedEncoding;
            bool hexadecimal = receiveHexBox.Checked;
            bool framing = receiveFrameBox.Checked;
            int gapMs = Decimal.ToInt32(receiveGapBox.Value);
            if (framing != receiveFraming || hexadecimal != receiveHex || encoding != receiveEncoding ||
                (framing && gapMs != receiveGapMs))
            {
                DrainLog(PendingCountSnapshot());
                receiveFramer.Flush();
                receiveDecoder.Reset(encoding);
            }

            receiveEncoding = encoding;
            receiveHex = hexadecimal;
            receiveFraming = framing;
            receiveGapMs = gapMs;
        }

        private int PendingCountSnapshot()
        {
            lock (receiveQueueGate)
                return pending.Count;
        }

        private void RefreshPorts()
        {
            string selected = portBox.SelectedItem as string;
            string[] ports;
            try
            {
                ports = SerialConnection.GetPortNames();
            }
            catch (Exception ex)
            {
                ReportError("读取串口列表失败：" + ex.Message);
                return;
            }

            portBox.BeginUpdate();
            try
            {
                portBox.Items.Clear();
                portBox.Items.AddRange(ports);
                int previous = Array.IndexOf(ports, selected);
                portBox.SelectedIndex = previous >= 0 ? previous : (ports.Length > 0 ? 0 : -1);
            }
            finally
            {
                portBox.EndUpdate();
            }
            SetStatus(ports.Length == 0 ? "未检测到串口。接入串口设备后点击刷新。" : "检测到 " + ports.Length + " 个串口", Muted);
            UpdateConnectionControls();
        }

        private void ToggleConnection()
        {
            if (connection.IsOpen)
            {
                autoSendBox.Checked = false;
                try
                {
                    connection.Close();
                    SetStatus("串口已关闭", Muted);
                }
                catch (Exception ex)
                {
                    ReportError("关闭串口失败：" + ex.Message);
                }
                if (!connection.IsOpen)
                {
                    DrainLog(int.MaxValue);
                    receiveFramer.Flush();
                }
                UpdateConnectionControls();
                return;
            }

            string portName = portBox.SelectedItem as string;
            int baud;
            if (portName == null || !int.TryParse(baudBox.Text.Trim(), out baud) || baud <= 0)
            {
                ReportError("请选择串口并输入有效的正整数波特率。");
                return;
            }

            var stopBits = new[] { StopBits.One, StopBits.OnePointFive, StopBits.Two };
            try
            {
                DrainLog(int.MaxValue);
                receiveFramer.Flush();
                receiveDecoder.Reset(receiveEncoding);
                connection.Open(portName, baud, (int)dataBitsBox.SelectedItem, (Parity)parityBox.SelectedIndex,
                    stopBits[stopBitsBox.SelectedIndex], (Handshake)handshakeBox.SelectedIndex);
                ResetCounts();
                SetStatus("串口已打开", Accent);
            }
            catch (Exception ex)
            {
                ReportError("打开 " + portName + " 失败：" + ex.Message);
            }
            UpdateConnectionControls();
        }

        private bool SendCurrent()
        {
            return SendPayload(sendInput.Text, sendHexBox.Checked, crlfBox.Checked, SelectedEncoding, null);
        }

        private bool SendPayload(string payload, bool hexadecimal, bool appendCrLf, Encoding encoding, string presetName)
        {
            if (!connection.IsOpen)
            {
                SetStatus("请先打开串口。", Warning);
                return false;
            }

            byte[] bytes = BuildSendPayload(payload, hexadecimal, appendCrLf, encoding);
            if (bytes == null)
                return false;

            try
            {
                connection.Write(bytes);
                pending.Enqueue(new LogEntry
                {
                    Time = DateTime.Now,
                    Bytes = bytes,
                    IsTransmit = true,
                    Text = hexadecimal ? SerialProtocol.FormatHex(bytes) : encoding.GetString(bytes)
                });
                string command = presetName == null ? "" : "「" + presetName + "」 ";
                SetStatus("已发送 " + command + bytes.Length.ToString("N0", CultureInfo.CurrentCulture) + " 字节", Accent);
                return true;
            }
            catch (Exception ex)
            {
                ReportError("发送失败：" + ex.Message);
                UpdateConnectionControls();
                return false;
            }
        }

        private byte[] BuildSendPayload(string payload, bool hexadecimal, bool appendCrLf, Encoding encoding)
        {
            try
            {
                byte[] bytes = SerialProtocol.BuildPayload(payload, hexadecimal, appendCrLf, encoding);
                if (bytes.Length > 0)
                    return bytes;
                SetStatus("请输入要发送的数据。", Warning);
            }
            catch (FormatException ex)
            {
                SetStatus(ex.Message, Warning);
            }
            catch (EncoderFallbackException)
            {
                SetStatus("发送内容包含当前编码无法表示的字符，请更改文本编码或使用 HEX 发送。", Warning);
            }
            return null;
        }

        private void DrainLog(int limit)
        {
            LogEntry entry;
            int count = 0;
            while (count < limit && pending.TryDequeue(out entry))
            {
                count++;
                if (entry.Bytes == null)
                {
                    log.AppendEntry(entry.Time, "ERR", entry.Text, timestampBox.Checked, Warning);
                    SetStatus(entry.Text, Warning);
                }
                else if (entry.IsTransmit)
                {
                    sentBytes += entry.Bytes.Length;
                    log.AppendEntry(entry.Time, "TX", entry.Text, timestampBox.Checked, Transmit);
                }
                else
                {
                    receivedBytes += entry.Bytes.Length;
                    if (receiveFraming)
                        receiveFramer.Add(entry.Time, entry.ArrivalTicks, entry.Bytes, receiveGapMs);
                    else
                    {
                        string decoded = receiveDecoder.Decode(entry.Bytes, receiveHex);
                        if (decoded.Length > 0)
                            log.AppendEntry(entry.Time, "RX", decoded, timestampBox.Checked, Accent);
                    }
                }
            }
            if (count > 0)
                UpdateCounts();
            if (receiveFraming)
                FlushIdleReceiveFrame();
        }

        private void FlushIdleReceiveFrame()
        {
            long nowTicks;
            lock (receiveQueueGate)
            {
                if (!pending.IsEmpty)
                    return;
                nowTicks = Stopwatch.GetTimestamp();
            }
            receiveFramer.FlushIfIdle(nowTicks, receiveGapMs);
        }

        private void AppendReceiveFrame(DateTime timestamp, byte[] bytes, long omittedBytes)
        {
            string decoded = receiveHex ? SerialProtocol.FormatHex(bytes) : receiveEncoding.GetString(bytes)
                .Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");
            if (omittedBytes > 0)
                decoded += "  …（省略 " + omittedBytes.ToString("N0", CultureInfo.CurrentCulture) + " 字节）";
            log.AppendEntry(timestamp, "RX", decoded, timestampBox.Checked, Accent);
        }

        private void SaveLog(object sender, EventArgs e)
        {
            using (var dialog = new SaveFileDialog())
            {
                dialog.Title = "保存串口日志";
                dialog.Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                dialog.DefaultExt = "txt";
                dialog.FileName = "serial-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt";
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                try
                {
                    DrainLog(PendingCountSnapshot());
                    File.WriteAllText(dialog.FileName, log.Text.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(true));
                    SetStatus("日志已保存  " + Path.GetFileName(dialog.FileName), Accent);
                }
                catch (Exception ex)
                {
                    ReportError("保存日志失败：" + ex.Message);
                }
            }
        }

        private void ReportError(string message)
        {
            log.AppendEntry(DateTime.Now, "ERR", message, timestampBox.Checked, Warning);
            SetStatus(message, Warning);
        }

        private void SetStatus(string message, Color color)
        {
            status.Text = message;
            status.ForeColor = color;
        }

        private void ResetCounts()
        {
            receivedBytes = 0;
            sentBytes = 0;
            UpdateCounts();
        }

        private void UpdateCounts()
        {
            receiveCount.Text = "RX  " + receivedBytes.ToString("N0", CultureInfo.CurrentCulture) + " B";
            sendCount.Text = "TX  " + sentBytes.ToString("N0", CultureInfo.CurrentCulture) + " B";
        }

        private void UpdateConnectionControls()
        {
            bool connected = connection.IsOpen;
            foreach (Control field in new Control[] { portBox, baudBox, dataBitsBox, parityBox, stopBitsBox, handshakeBox, refreshButton })
                field.Enabled = !connected;
            connectionButton.Enabled = connected || portBox.SelectedIndex >= 0;
            connectionButton.Text = connected ? "关闭串口" : "打开串口";
            connectionStatus.Text = connected ? portBox.Text + "  ·  " + baudBox.Text.Trim() + " bps  ·  已连接" : "已断开";
            connectionStatus.ForeColor = connected ? Accent : Muted;
            sendButton.Enabled = connected;
            if (presetRows != null)
                presetRows.Enabled = connected;
            autoSendBox.Enabled = connected;
            if (!connected)
                autoSendBox.Checked = false;
        }

        protected override void Dispose(bool disposing)
        {
            try
            {
                if (disposing)
                {
                    sendTimer.Dispose();
                    logTimer.Dispose();
                    receiveFramer.Dispose();
                    toolTip.Dispose();
                    try
                    {
                        connection.Dispose();
                    }
                    catch (IOException)
                    {
                        // The driver can fail while closing a disconnected USB adapter.
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // The port is already unavailable during form teardown.
                    }
                }
            }
            finally
            {
                base.Dispose(disposing);
                if (disposing)
                {
                    if (logoImage != null)
                        logoImage.Dispose();
                    if (applicationIcon != null)
                        applicationIcon.Dispose();
                }
            }
        }

        internal static TableLayoutPanel Grid(int columns, int rows)
        {
            var panel = new TableLayoutPanel
            {
                ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill,
                Margin = Padding.Empty, GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
            if (columns == 1)
                panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            if (rows == 1)
                panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            return panel;
        }

        internal static TableLayoutPanel Card(int columns, int rows)
        {
            var panel = Grid(columns, rows);
            panel.BackColor = Surface;
            panel.Padding = new Padding(16, 12, 16, 14);
            return panel;
        }

        internal static Label LabelFor(string text, Font font, Color color)
        {
            return new Label
            {
                Text = text, Font = font, ForeColor = color, TextAlign = ContentAlignment.MiddleLeft,
                Dock = DockStyle.Fill, Margin = Padding.Empty, UseMnemonic = false
            };
        }

        internal static ComboBox Combo(string name, bool editable, object[] choices, int selected)
        {
            var box = new ComboBox
            {
                AccessibleName = name, Dock = DockStyle.Fill, Margin = Padding.Empty,
                DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList,
                DropDownHeight = 240, FlatStyle = FlatStyle.Flat, BackColor = Input, ForeColor = Foreground,
                Font = BodyFont, IntegralHeight = false
            };
            box.Items.AddRange(choices);
            box.SelectedIndex = selected;
            if (!editable)
            {
                box.DrawMode = DrawMode.OwnerDrawFixed;
                box.ItemHeight = BodyFont.Height + 4;
                box.DrawItem += delegate(object sender, DrawItemEventArgs e)
                {
                    bool dropdown = (e.State & DrawItemState.ComboBoxEdit) == 0;
                    bool highlighted = dropdown && (e.State & DrawItemState.Selected) != 0;
                    using (var brush = new SolidBrush(highlighted ? Border : Input))
                        e.Graphics.FillRectangle(brush, e.Bounds);
                    if (e.Index >= 0)
                    {
                        Rectangle bounds = Rectangle.Inflate(e.Bounds, -3, 0);
                        TextRenderer.DrawText(e.Graphics, box.GetItemText(box.Items[e.Index]), e.Font, bounds,
                            box.Enabled ? Foreground : Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    }
                    if (highlighted)
                        e.DrawFocusRectangle();
                };
            }
            return box;
        }

        internal static Button ButtonFor(string text, int width, bool primary)
        {
            var button = new DarkButton
            {
                Text = text, Width = width, Height = 30, Margin = new Padding(7, 0, 0, 0),
                FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Cursor = Cursors.Hand,
                BackColor = primary ? Accent : Surface, ForeColor = primary ? Background : Foreground
            };
            button.FlatAppearance.BorderColor = primary ? Accent : Border;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(255, 213, 156) : Border;
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(230, 162, 83) : Input;
            return button;
        }

        internal static CheckBox Toggle(string text, int width, bool initial)
        {
            var toggle = new DarkToggle
            {
                Appearance = Appearance.Button, Text = text, Width = width, Height = 30,
                Margin = new Padding(7, 0, 0, 0), TextAlign = ContentAlignment.MiddleCenter,
                FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Cursor = Cursors.Hand,
                Checked = initial, AutoSize = false
            };
            toggle.FlatAppearance.MouseOverBackColor = Border;
            toggle.FlatAppearance.MouseDownBackColor = Input;
            toggle.FlatAppearance.CheckedBackColor = ToggleSelected;
            EventHandler paintState = delegate
            {
                toggle.BackColor = toggle.Checked ? ToggleSelected : Surface;
                toggle.ForeColor = toggle.Checked ? Accent : Muted;
                toggle.FlatAppearance.BorderColor = toggle.Checked ? Color.FromArgb(130, 98, 73) : Border;
            };
            toggle.CheckedChanged += paintState;
            paintState(toggle, EventArgs.Empty);
            return toggle;
        }

        private static void DrawInactiveButton(ButtonBase button, PaintEventArgs e)
        {
            Rectangle bounds = button.ClientRectangle;
            if (bounds.Width < 2 || bounds.Height < 2)
                return;

            using (var fill = new SolidBrush(InactiveSurface))
                e.Graphics.FillRectangle(fill, bounds);
            using (var outline = new Pen(Border))
                e.Graphics.DrawRectangle(outline, 0, 0, bounds.Width - 1, bounds.Height - 1);

            Padding padding = button.Padding;
            Rectangle textBounds = Rectangle.FromLTRB(3 + padding.Left, padding.Top,
                bounds.Right - 3 - padding.Right, bounds.Bottom - padding.Bottom);
            if (textBounds.Width <= 0 || textBounds.Height <= 0)
                return;

            var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsClipping;
            flags |= button.TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter;
            flags |= button.UseMnemonic ? TextFormatFlags.HidePrefix : TextFormatFlags.NoPrefix;
            if (button.AutoEllipsis)
                flags |= TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, button.Text, button.Font, textBounds, InactiveText, flags);
        }

        private sealed class DarkButton : Button
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                if (Enabled)
                    base.OnPaint(e);
                else
                    DrawInactiveButton(this, e);
            }
        }

        private sealed class DarkToggle : CheckBox
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                if (Enabled)
                    base.OnPaint(e);
                else
                    DrawInactiveButton(this, e);
            }
        }

        private static FlowLayoutPanel Bar(FlowDirection direction)
        {
            return new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = direction, WrapContents = false, Margin = Padding.Empty
            };
        }

        internal static Control SectionHeader(string title, params Control[] actions)
        {
            var row = Grid(2, 1);
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var heading = LabelFor(title, HeadingFont, Foreground);
            heading.Margin = new Padding(0, 0, 0, 9);
            row.Controls.Add(heading, 0, 0);
            var toolbar = Bar(FlowDirection.LeftToRight);
            toolbar.AutoSize = true;
            toolbar.Controls.AddRange(actions);
            row.Controls.Add(toolbar, 1, 0);
            return row;
        }

        private static Control Field(string caption, Control input)
        {
            var row = Grid(1, 3);
            row.RowStyles.Add(new RowStyle(SizeType.Absolute, 23));
            row.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            row.Controls.Add(LabelFor(caption, BodyFont, Muted), 0, 0);
            row.Controls.Add(input, 0, 1);
            return row;
        }

        private static Control FieldPair(string first, Control firstInput, string second, Control secondInput)
        {
            var row = Grid(3, 1);
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 10));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            row.Controls.Add(Field(first, firstInput), 0, 0);
            row.Controls.Add(Field(second, secondInput), 2, 0);
            return row;
        }

        internal static Control EditorFrame(Control editor)
        {
            var frame = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Border, Padding = new Padding(1) };
            var inset = new Panel { Dock = DockStyle.Fill, BackColor = Input, Padding = new Padding(9, 7, 7, 7) };
            editor.Dock = DockStyle.Fill;
            editor.Margin = Padding.Empty;
            inset.Controls.Add(editor);
            frame.Controls.Add(inset);
            return frame;
        }

        private struct LogEntry
        {
            public DateTime Time;
            public long ArrivalTicks;
            public byte[] Bytes;
            public bool IsTransmit;
            public string Text;
        }
    }
}
