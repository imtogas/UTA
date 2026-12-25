using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace UTA.Player;

internal sealed class VideoSurface:Forms.Panel
{
    [DllImport("user32.dll")]static extern IntPtr SetCursor(IntPtr cursor);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<bool>? BrowseRequested {get;set;}
    bool cursorHidden;
    public void HidePointer(bool hide)
    {
        if(cursorHidden==hide)return;
        cursorHidden=hide;
        if(!IsHandleCreated||!ClientRectangle.Contains(PointToClient(Forms.Cursor.Position)))return;
        SetCursor(hide?IntPtr.Zero:Forms.Cursors.Default.Handle);
    }
    protected override void WndProc(ref Forms.Message m)
    {
        // Consume both halves here so Windows does not synthesize another browser command.
        if(m.Msg is 0x020B or 0x020C or 0x020D && BrowseRequested!=null)
        {
            int button=(int)(m.WParam.ToInt64()>>16)&0xffff;
            if(m.Msg!=0x020C && button is 1 or 2)BrowseRequested(button==2);
            m.Result=new IntPtr(1);
            return;
        }
        if(m.Msg==0x20&&cursorHidden)
        {
            SetCursor(IntPtr.Zero);
            m.Result=new IntPtr(1);
            return;
        }
        base.WndProc(ref m);
    }
}
