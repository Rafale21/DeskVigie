using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class PopupClickGuard
{
    [DllImport("user32.dll")] private static extern int GetMessageTime();
    private Rectangle target;
    private int messageTime;
    private bool armed;

    public void Bind(ContextMenuStrip menu, Control owner, Func<Rectangle> anchor, Func<Point, Point> logical)
    {
        menu.Closing += delegate(object sender, ToolStripDropDownClosingEventArgs e)
        {
            if (e.CloseReason != ToolStripDropDownCloseReason.AppClicked) return;
            Rectangle button = anchor();
            if (!button.Contains(logical(owner.PointToClient(Cursor.Position)))) return;
            target = button;
            messageTime = GetMessageTime();
            armed = true;
        };
    }

    public bool Consumes(Point point)
    {
        // A popup can close in WinForms before the press reaches its owner.
        // Match that Windows message, independently of repaint or timer events.
        bool samePress = armed && messageTime == GetMessageTime() && target.Contains(point);
        armed = false;
        return samePress;
    }
}
