using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MeetingText {
 sealed partial class MainForm {
  void StyleScroll(Control target){
   var rail=new ScrollRail(this,target);
   target.Parent.Controls.Add(rail);
   rail.BringToFront();
   rail.Sync();
  }
  sealed class ScrollRail:Control {
   readonly MainForm form;
   readonly Control target;
   readonly Timer timer=new Timer{Interval=100};
   bool dragging;
   int grab;
   [StructLayout(LayoutKind.Sequential)]
   struct ScrollInfo {
    public uint Size,Mask;
    public int Min,Max;
    public uint Page;
    public int Pos,Track;
   }
   [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr hwnd,int bar,ref ScrollInfo info);
   [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);
   [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wp,ref ScrollPoint pos);
   ScrollInfo info;
   Rectangle thumb;
   internal ScrollRail(MainForm form,Control target){
    this.form=form;this.target=target;
    SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
    TabStop=false;AccessibleName="Прокрутка";
    target.LocationChanged+=Changed;target.SizeChanged+=Changed;target.VisibleChanged+=Changed;
    target.HandleCreated+=Changed;target.Disposed+=delegate{Dispose();};
    timer.Tick+=delegate{Sync();};timer.Start();
   }
   void Changed(object sender,EventArgs e){Sync();}
   internal void Sync(){
    if(IsDisposed||target.IsDisposed||target.Parent==null)return;
    if(!target.Visible){Visible=false;return;}
    int width=SystemInformation.VerticalScrollBarWidth;
    int border=target is TextBoxBase&&((TextBoxBase)target).BorderStyle!=BorderStyle.None?1:0;
    SetBounds(target.Right-width-border,target.Top+border,width,target.Height-2*border);
    var before=thumb;
    info=new ScrollInfo{Size=(uint)Marshal.SizeOf(typeof(ScrollInfo)),Mask=7};
    bool valid=target.IsHandleCreated&&GetScrollInfo(target.Handle,1,ref info);
    int range=info.Max-info.Min+1;
    int travel=Math.Max(0,Height-8);
    thumb=Rectangle.Empty;
    if(valid&&range>info.Page&&info.Page>0&&travel>0){
     int h=Math.Min(travel,Math.Max(form.P(24),(int)(travel*(double)info.Page/range)));
     int y=4+(int)((travel-h)*(double)(info.Pos-info.Min)/Math.Max(1,range-info.Page));
     thumb=new Rectangle(Math.Max(2,(Width-form.P(5))/2),y,Math.Max(3,form.P(5)),h);
    }
    bool show=!(target is Panel)||!thumb.IsEmpty;
    if(show&&!Visible){Visible=true;BringToFront();}
    else if(!show)Visible=false;
    if(before!=thumb||BackColor!=target.BackColor){BackColor=target.BackColor;Invalidate();}
   }
   protected override void OnPaint(PaintEventArgs e){
    e.Graphics.Clear(target.BackColor);
    if(thumb.IsEmpty)return;
    e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
    using(var brush=new SolidBrush(dragging?form.mint:Mix(form.dim,target.BackColor,.42f)))
    using(var shape=Round(thumb.X,thumb.Y,thumb.Width,thumb.Height,thumb.Width/2f))
     e.Graphics.FillPath(brush,shape);
   }
   protected override void OnMouseDown(MouseEventArgs e){
    base.OnMouseDown(e);
    if(e.Button!=MouseButtons.Left||thumb.IsEmpty)return;
    if(e.Y>=thumb.Top&&e.Y<thumb.Bottom){dragging=true;grab=e.Y-thumb.Y;Capture=true;Invalidate();}
    else {SendMessage(target.Handle,0x115,(IntPtr)(e.Y<thumb.Top?2:3),IntPtr.Zero);Sync();}
   }
   protected override void OnMouseMove(MouseEventArgs e){
    base.OnMouseMove(e);
    if(!dragging)return;
    int max=info.Max-(int)info.Page+1,travel=Height-8-thumb.Height;
    if(travel<=0)return;
    int value=info.Min+(int)((max-info.Min)*Math.Max(0,Math.Min(1,(e.Y-grab-4)/(double)travel)));
    if(target is Panel)((Panel)target).AutoScrollPosition=new Point(0,value);
    else if(target is RichTextBox){
     var pos=new ScrollPoint{Y=value};SendMessage(target.Handle,0x04de,IntPtr.Zero,ref pos);
    }else SendMessage(target.Handle,0x00b6,IntPtr.Zero,(IntPtr)(value-info.Pos));
    Sync();
   }
   protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);dragging=false;Capture=false;Invalidate();}
   protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);dragging=false;Invalidate();}
   protected override void OnMouseWheel(MouseEventArgs e){
    int lines=Math.Max(1,SystemInformation.MouseWheelScrollLines);
    for(int i=0;i<lines*Math.Max(1,Math.Abs(e.Delta)/120);i++)
     SendMessage(target.Handle,0x115,(IntPtr)(e.Delta>0?0:1),IntPtr.Zero);
    Sync();
   }
   protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
  }
 }
}
