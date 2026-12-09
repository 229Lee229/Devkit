using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SerialAssistant
{
    internal sealed class SerialLogView : RichTextBox
    {
        private const int DisplayLimit = 600000;
        private const int TrimSize = 100000;
        private const int GetFirstVisibleLineMessage = 0x00CE;
        private const int LineScrollMessage = 0x00B6;
        private const int VerticalScrollMessage = 0x0115;
        private const int MouseWheelMessage = 0x020A;
        private const int KeyDownMessage = 0x0100;
        private const int VerticalScrollBar = 1;
        private const int ScrollToBottom = 7;
        private const uint ScrollRangePageAndPosition = 7;

        private static readonly Color TimestampColor = Color.FromArgb(174, 157, 149);
        private static readonly Color HighlightColor = Color.FromArgb(68, 51, 39);
        private bool autoScrollEnabled = true;
        private bool followingTail = true;
        private bool updatingView;
        private int highlightStart = -1;
        private int highlightLength;

        public SerialLogView()
        {
            BackColor = MainForm.Input;
            ForeColor = MainForm.Foreground;
            BorderStyle = BorderStyle.None;
            Font = MainForm.MonoFont;
            DetectUrls = false;
            ReadOnly = true;
            ScrollBars = RichTextBoxScrollBars.Vertical;
            WordWrap = true;
        }

        public bool AutoScrollEnabled
        {
            get { return autoScrollEnabled; }
            set
            {
                if (autoScrollEnabled == value)
                    return;
                autoScrollEnabled = value;
                followingTail = value;
                if (value && IsHandleCreated)
                    FollowLatestRecord();
            }
        }

        public void AppendEntry(DateTime timestamp, string direction, string payload, bool showTimestamp, Color directionColor)
        {
            direction = direction ?? String.Empty;
            string displayText = (payload ?? String.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Replace('\0', '\u2400');
            if (!displayText.EndsWith("\n", StringComparison.Ordinal))
                displayText += "\n";

            int selectionStart = SelectionStart;
            int selectionEnd = selectionStart + SelectionLength;
            bool followTail = autoScrollEnabled && followingTail && selectionStart == selectionEnd;
            int topLine = followTail ? 0 : GetFirstVisibleLine();
            int topCharacter = !followTail && (long)TextLength + displayText.Length + direction.Length + 19 > DisplayLimit
                ? GetFirstCharIndexFromLine(topLine) : -1;

            updatingView = true;
            try
            {
                Select(TextLength, 0);
                SelectionBackColor = BackColor;
                if (showTimestamp)
                    AppendPart("[" + timestamp.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + "]  ", TimestampColor);
                AppendPart(direction + "  ", directionColor);
                AppendPart(displayText, ForeColor);

                int removed = TrimLog();
                AdjustHighlightAfterTrim(removed);
                ClearUndo();

                if (followTail)
                {
                    FollowLatestRecord();
                    return;
                }

                selectionStart = Math.Max(0, selectionStart - removed);
                selectionEnd = Math.Max(0, selectionEnd - removed);
                Select(selectionStart, selectionEnd - selectionStart);
                if (removed > 0)
                    topLine = topCharacter < removed ? 0 : GetLineFromCharIndex(topCharacter - removed);
                RestoreTopLine(topLine);
            }
            finally
            {
                updatingView = false;
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (!autoScrollEnabled || updatingView || !IsNavigationMessage(message))
            {
                base.WndProc(ref message);
                return;
            }

            int topLine = GetFirstVisibleLine();
            bool scrollToEnd = message.Msg == VerticalScrollMessage && (message.WParam.ToInt64() & 0xffff) == ScrollToBottom;
            scrollToEnd |= message.Msg == KeyDownMessage && message.WParam.ToInt32() == (int)Keys.End &&
                (ModifierKeys & Keys.Control) != 0;
            base.WndProc(ref message);

            if (scrollToEnd)
                followingTail = true;
            else if (!followingTail || topLine != GetFirstVisibleLine())
                followingTail = IsAtBottom();
        }

        private static bool IsNavigationMessage(Message message)
        {
            if (message.Msg == VerticalScrollMessage || message.Msg == MouseWheelMessage)
                return true;
            if (message.Msg != KeyDownMessage)
                return false;
            Keys key = (Keys)message.WParam.ToInt32();
            return key == Keys.Up || key == Keys.Down || key == Keys.PageUp || key == Keys.PageDown ||
                key == Keys.Home || key == Keys.End || key == Keys.Left || key == Keys.Right;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || SelectionLength != 0 || TextLength == 0)
                return;

            int line = GetLineFromCharIndex(GetCharIndexFromPosition(e.Location));
            int start = GetFirstCharIndexFromLine(line);
            int end = GetFirstCharIndexFromLine(line + 1);
            if (end < 0)
                end = TextLength;
            if (start < 0 || start >= end || (highlightStart == start && highlightLength == end - start))
                return;

            int topLine = GetFirstVisibleLine();
            int caretPosition = SelectionStart;
            if (highlightStart >= 0)
            {
                Select(highlightStart, highlightLength);
                SelectionBackColor = BackColor;
            }

            highlightStart = start;
            highlightLength = end - start;
            Select(highlightStart, highlightLength);
            SelectionBackColor = HighlightColor;
            Select(caretPosition, 0);
            RestoreTopLine(topLine);
            ClearUndo();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            if (TextLength == 0)
            {
                highlightStart = -1;
                highlightLength = 0;
                followingTail = autoScrollEnabled;
            }
            base.OnTextChanged(e);
        }

        private void FollowLatestRecord()
        {
            Select(TextLength, 0);
            SendMessage(Handle, VerticalScrollMessage, new IntPtr(ScrollToBottom), IntPtr.Zero);
        }

        private bool IsAtBottom()
        {
            var info = new ScrollInfo { Size = Marshal.SizeOf(typeof(ScrollInfo)), Mask = ScrollRangePageAndPosition };
            if (!GetScrollInfo(Handle, VerticalScrollBar, ref info))
                return true;
            // Rich Edit can report its bottom thumb position one unit below the computed maximum.
            return info.Position >= info.Maximum - info.PageSize;
        }

        private int GetFirstVisibleLine()
        {
            return SendMessage(Handle, GetFirstVisibleLineMessage, IntPtr.Zero, IntPtr.Zero).ToInt32();
        }

        private void RestoreTopLine(int line)
        {
            int delta = line - GetFirstVisibleLine();
            if (delta != 0)
                SendMessage(Handle, LineScrollMessage, IntPtr.Zero, new IntPtr(delta));
        }

        private void AdjustHighlightAfterTrim(int removed)
        {
            if (removed == 0 || highlightStart < 0)
                return;
            int end = highlightStart + highlightLength - removed;
            highlightStart = end <= 0 ? -1 : Math.Max(0, highlightStart - removed);
            highlightLength = end <= 0 ? 0 : end - highlightStart;
        }

        private void AppendPart(string value, Color color)
        {
            SelectionColor = color;
            SelectedText = value;
        }

        private int TrimLog()
        {
            int length = TextLength;
            if (length <= DisplayLimit)
                return 0;

            int removeCount = length - DisplayLimit + TrimSize;
            string content = Text;
            int recordEnd = content.IndexOf('\n', removeCount, Math.Min(4096, content.Length - removeCount));
            if (recordEnd >= 0)
                removeCount = recordEnd + 1;
            else if (Char.IsLowSurrogate(content[removeCount]) && Char.IsHighSurrogate(content[removeCount - 1]))
                removeCount++;

            Select(0, removeCount);
            bool wasReadOnly = ReadOnly;
            try
            {
                // Rich Edit uses WM_CLEAR for an empty replacement, which is disabled in read-only mode.
                ReadOnly = false;
                SelectedText = String.Empty;
            }
            finally
            {
                ReadOnly = wasReadOnly;
            }
            return removeCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ScrollInfo
        {
            public int Size;
            public uint Mask;
            public int Minimum;
            public int Maximum;
            public int PageSize;
            public int Position;
            public int TrackPosition;
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool GetScrollInfo(IntPtr windowHandle, int scrollBar, ref ScrollInfo info);

        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        private static extern IntPtr SendMessage(IntPtr windowHandle, int message, IntPtr wParam, IntPtr lParam);
    }
}
