using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace SerialAssistant
{
    internal sealed class TxPresetDialog : Form
    {
        private readonly ListBox presetList = new ListBox();
        private readonly TextBox nameBox = new TextBox();
        private readonly TextBox payloadBox = new TextBox();
        private readonly CheckBox hexBox = MainForm.Toggle("HEX 发送", 96, false);
        private readonly CheckBox newlineBox = MainForm.Toggle("追加 CRLF", 112, false);
        private readonly ComboBox encodingBox = MainForm.Combo("指令编码", false,
            new object[]
            {
                new EncodingChoice(65001, "UTF-8"), new EncodingChoice(936, "GBK"),
                new EncodingChoice(54936, "GB18030"), new EncodingChoice(20127, "ASCII")
            }, 0);
        private readonly Label status = MainForm.LabelFor("", MainForm.BodyFont, MainForm.Muted);
        private readonly Button newButton = MainForm.ButtonFor("新建", 0, false);
        private readonly Button deleteButton = MainForm.ButtonFor("删除", 0, false);
        private readonly Button saveButton = MainForm.ButtonFor("保存指令", 0, true);
        private readonly int defaultCodePage;
        private readonly Action<IList<TxPreset>> savePresets;
        private List<TxPreset> presets;
        private int editingIndex = -1;
        private bool updatingList;

        public TxPresetDialog(IList<TxPreset> presets, int defaultCodePage, Action<IList<TxPreset>> savePresets)
        {
            this.presets = new List<TxPreset>(presets);
            this.defaultCodePage = defaultCodePage;
            this.savePresets = savePresets;

            Text = "TX 指令管理";
            Font = MainForm.BodyFont;
            BackColor = MainForm.Background;
            ForeColor = MainForm.Foreground;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ClientSize = new Size(744, 423);
            MinimumSize = new Size(680, 384);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ShowIcon = false;
            MinimizeBox = false;
            MaximizeBox = false;

            BuildLayout();
            WireEvents();
            RefreshList(this.presets.Count == 0 ? -1 : 0);
            Shown += delegate { SelectEditor(); };
        }

        private void BuildLayout()
        {
            var root = MainForm.Grid(3, 1);
            root.Padding = new Padding(18);
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 214));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.Controls.Add(BuildPresetList(), 0, 0);
            root.Controls.Add(BuildEditor(), 2, 0);
            Controls.Add(root);
        }

        private Control BuildPresetList()
        {
            var panel = MainForm.Card(1, 3);
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            panel.Controls.Add(MainForm.LabelFor("已保存指令", MainForm.HeadingFont, MainForm.Foreground), 0, 0);

            presetList.AccessibleName = "已保存指令";
            presetList.BorderStyle = BorderStyle.None;
            presetList.BackColor = MainForm.Input;
            presetList.ForeColor = MainForm.Foreground;
            presetList.IntegralHeight = false;
            presetList.DrawMode = DrawMode.OwnerDrawFixed;
            presetList.ItemHeight = Font.Height + 10;
            presetList.DrawItem += DrawPreset;
            panel.Controls.Add(MainForm.EditorFrame(presetList), 0, 1);

            var actions = MainForm.Grid(2, 1);
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            actions.Padding = new Padding(0, 10, 0, 0);
            newButton.Dock = DockStyle.Fill;
            newButton.Margin = new Padding(0, 0, 4, 0);
            deleteButton.Dock = DockStyle.Fill;
            deleteButton.Margin = new Padding(4, 0, 0, 0);
            actions.Controls.Add(newButton, 0, 0);
            actions.Controls.Add(deleteButton, 1, 0);
            panel.Controls.Add(actions, 0, 2);
            return panel;
        }

        private Control BuildEditor()
        {
            var panel = MainForm.Card(1, 7);
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

            panel.Controls.Add(MainForm.LabelFor("指令名称", MainForm.BodyFont, MainForm.Muted), 0, 0);
            nameBox.AccessibleName = "指令名称";
            nameBox.MaxLength = 80;
            nameBox.BorderStyle = BorderStyle.None;
            nameBox.BackColor = MainForm.Input;
            nameBox.ForeColor = MainForm.Foreground;
            panel.Controls.Add(MainForm.EditorFrame(nameBox), 0, 1);

            panel.Controls.Add(MainForm.LabelFor("发送内容", MainForm.BodyFont, MainForm.Muted), 0, 2);
            payloadBox.AccessibleName = "发送内容";
            payloadBox.Multiline = true;
            payloadBox.AcceptsReturn = true;
            payloadBox.WordWrap = false;
            payloadBox.ScrollBars = ScrollBars.Both;
            payloadBox.MaxLength = 0;
            payloadBox.Font = MainForm.MonoFont;
            payloadBox.BorderStyle = BorderStyle.None;
            payloadBox.BackColor = MainForm.Input;
            payloadBox.ForeColor = MainForm.Foreground;
            panel.Controls.Add(MainForm.EditorFrame(payloadBox), 0, 3);

            var options = MainForm.Grid(4, 1);
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 119));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            options.Padding = new Padding(0, 12, 0, 0);
            hexBox.Margin = Padding.Empty;
            newlineBox.Margin = Padding.Empty;
            encodingBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            options.Controls.Add(hexBox, 0, 0);
            options.Controls.Add(newlineBox, 1, 0);
            options.Controls.Add(MainForm.LabelFor("编码", MainForm.BodyFont, MainForm.Muted), 2, 0);
            options.Controls.Add(encodingBox, 3, 0);
            panel.Controls.Add(options, 0, 4);

            status.AutoEllipsis = true;
            panel.Controls.Add(status, 0, 5);

            var footer = MainForm.Grid(3, 1);
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74));
            var closeButton = MainForm.ButtonFor("关闭", 0, false);
            closeButton.DialogResult = DialogResult.Cancel;
            closeButton.Dock = DockStyle.Fill;
            saveButton.Dock = DockStyle.Fill;
            footer.Controls.Add(saveButton, 1, 0);
            footer.Controls.Add(closeButton, 2, 0);
            panel.Controls.Add(footer, 0, 6);
            AcceptButton = saveButton;
            CancelButton = closeButton;
            return panel;
        }

        private void WireEvents()
        {
            presetList.SelectedIndexChanged += delegate
            {
                if (updatingList)
                    return;
                if (CanDiscardChanges())
                    LoadEditor(presetList.SelectedIndex);
                else
                    SelectPreset(editingIndex);
            };
            newButton.Click += delegate
            {
                if (editingIndex < 0 || CanDiscardChanges())
                {
                    if (editingIndex >= 0)
                    {
                        SelectPreset(-1);
                        LoadEditor(-1);
                    }
                    nameBox.Focus();
                }
            };
            deleteButton.Click += delegate { DeletePreset(); };
            saveButton.Click += delegate { SavePreset(); };
            hexBox.CheckedChanged += delegate { encodingBox.Enabled = !hexBox.Checked; };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if ((e.CloseReason == CloseReason.UserClosing || e.CloseReason == CloseReason.None) && !CanDiscardChanges())
                    e.Cancel = true;
            };
        }

        private void DrawPreset(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0)
                return;

            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(selected ? MainForm.Border : MainForm.Input))
                e.Graphics.FillRectangle(brush, e.Bounds);
            var bounds = Rectangle.Inflate(e.Bounds, -6, 0);
            TextRenderer.DrawText(e.Graphics, (string)presetList.Items[e.Index], e.Font, bounds,
                selected ? MainForm.Accent : MainForm.Foreground, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (selected)
                e.DrawFocusRectangle();
        }

        private void RefreshList(int selectedIndex)
        {
            updatingList = true;
            presetList.BeginUpdate();
            try
            {
                presetList.Items.Clear();
                foreach (TxPreset preset in presets)
                    presetList.Items.Add(preset.Name);
                presetList.SelectedIndex = selectedIndex;
            }
            finally
            {
                presetList.EndUpdate();
                updatingList = false;
            }
            LoadEditor(selectedIndex);
        }

        private void SelectPreset(int index)
        {
            updatingList = true;
            try { presetList.SelectedIndex = index; }
            finally { updatingList = false; }
        }

        private void SelectEditor()
        {
            if (editingIndex < 0)
                nameBox.Focus();
            else
                presetList.Focus();
        }

        private void LoadEditor(int index)
        {
            editingIndex = index;
            TxPreset preset = index >= 0 ? presets[index] : new TxPreset { Name = "", Payload = "", CodePage = defaultCodePage };
            nameBox.Text = preset.Name;
            payloadBox.Text = preset.Payload;
            hexBox.Checked = preset.Hexadecimal;
            newlineBox.Checked = preset.AppendCrLf;
            SelectEncoding(preset.CodePage);
            deleteButton.Enabled = index >= 0;
            SetStatus("", false);
        }

        private void SelectEncoding(int codePage)
        {
            for (int index = 0; index < encodingBox.Items.Count; index++)
            {
                if (((EncodingChoice)encodingBox.Items[index]).CodePage == codePage)
                {
                    encodingBox.SelectedIndex = index;
                    return;
                }
            }
            string displayName = Encoding.GetEncoding(codePage).WebName;
            encodingBox.SelectedIndex = encodingBox.Items.Add(new EncodingChoice(codePage, displayName));
        }

        private bool CanDiscardChanges()
        {
            TxPreset previous = editingIndex >= 0 ? presets[editingIndex] : new TxPreset { Name = "", Payload = "", CodePage = defaultCodePage };
            if (nameBox.Text == previous.Name && payloadBox.Text == previous.Payload && hexBox.Checked == previous.Hexadecimal &&
                newlineBox.Checked == previous.AppendCrLf && CurrentCodePage == previous.CodePage)
                return true;

            return MessageBox.Show(this, "当前指令有未保存的修改。要放弃修改吗？", Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void SavePreset()
        {
            string name = nameBox.Text.Trim();
            if (name.Length == 0)
            {
                SetStatus("请输入指令名称。", true);
                nameBox.Focus();
                return;
            }
            for (int index = 0; index < presets.Count; index++)
            {
                if (index != editingIndex && string.Equals(presets[index].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    SetStatus("已有同名指令，请换一个名称。", true);
                    nameBox.Focus();
                    return;
                }
            }

            var preset = new TxPreset
            {
                Name = name,
                Payload = payloadBox.Text,
                Hexadecimal = hexBox.Checked,
                AppendCrLf = newlineBox.Checked,
                CodePage = CurrentCodePage
            };
            if (!ValidatePayload(preset))
            {
                payloadBox.Focus();
                return;
            }

            var updated = new List<TxPreset>(presets);
            int indexToSelect = editingIndex;
            if (editingIndex >= 0)
                updated[editingIndex] = preset;
            else
            {
                indexToSelect = updated.Count;
                updated.Add(preset);
            }
            SaveChanges(updated, indexToSelect, "已保存「" + name + "」。");
        }

        private bool ValidatePayload(TxPreset preset)
        {
            try
            {
                byte[] bytes = SerialProtocol.BuildPayload(preset.Payload, preset.Hexadecimal, preset.AppendCrLf,
                    Encoding.GetEncoding(preset.CodePage));
                if (bytes.Length > 0)
                    return true;
                SetStatus("请输入要发送的数据。", true);
            }
            catch (FormatException e)
            {
                SetStatus(e.Message, true);
            }
            catch (EncoderFallbackException)
            {
                SetStatus("当前编码无法表示指令中的字符，请更改编码或使用 HEX。", true);
            }
            return false;
        }

        private void DeletePreset()
        {
            if (editingIndex < 0)
                return;

            string name = presets[editingIndex].Name;
            if (MessageBox.Show(this, "要删除指令「" + name + "」吗？", Text, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            var updated = new List<TxPreset>(presets);
            updated.RemoveAt(editingIndex);
            SaveChanges(updated, Math.Min(editingIndex, updated.Count - 1), "已删除「" + name + "」。");
        }

        private void SaveChanges(List<TxPreset> updated, int selectedIndex, string message)
        {
            try
            {
                savePresets(updated);
            }
            catch (Exception e)
            {
                SetStatus("保存指令失败。" + e.Message, true);
                return;
            }

            presets = updated;
            RefreshList(selectedIndex);
            SetStatus(message, false);
        }

        private void SetStatus(string message, bool isError)
        {
            status.Text = message;
            status.ForeColor = isError ? MainForm.Warning : MainForm.Muted;
        }

        private int CurrentCodePage
        {
            get { return ((EncodingChoice)encodingBox.SelectedItem).CodePage; }
        }

        private sealed class EncodingChoice
        {
            private readonly string name;
            public readonly int CodePage;

            public EncodingChoice(int codePage, string name)
            {
                CodePage = codePage;
                this.name = name;
            }

            public override string ToString()
            {
                return name;
            }
        }
    }
}
