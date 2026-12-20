using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MeetingText {
 sealed partial class MainForm {
  Popup popup;
  void ShowOptions(Tile anchor,string[] labels,string[] icons,int selected,Action<int> choose,int width){
   if(popup!=null){
    bool same=popup.AnchorButton==anchor;
    popup.Dismiss();
    if(same)return;
   }
   popup=new Popup(this,anchor,labels,icons,selected,choose,width);
   popup.Open();
  }
  sealed class Popup:Panel,IMessageFilter {
   readonly MainForm form;
   internal readonly Tile AnchorButton;
   readonly Action<int> choose;
   readonly Button[] rows;
   int focused;
   bool closed;
   internal Popup(MainForm owner,Tile anchor,string[] labels,string[] icons,int selected,Action<int> action,int width){
    form=owner;AnchorButton=anchor;choose=action;
    DoubleBuffered=true;BackColor=form.card;ForeColor=form.ink;
    int pad=form.P(7),h=form.P(39);
    Size=new Size(form.P(width),2*pad+Math.Min(6,labels.Length)*h);
    int left=anchor.Left>form.ClientSize.Width/2?anchor.Right-Width:anchor.Left;
    int top=anchor.Bottom+form.P(4);
    if(top+Height>form.ClientSize.Height-form.P(8))top=anchor.Top-Height-form.P(4);
    Location=new Point(Math.Max(form.P(8),Math.Min(left,form.ClientSize.Width-Width-form.P(8))),Math.Max(form.P(6),top));
    using(var shape=Round(0,0,Width,Height,form.P(15)))Region=new Region(shape);
    var list=new Panel{AutoScroll=true,BackColor=BackColor,Bounds=new Rectangle(pad,pad,Width-pad*2,Height-pad*2)};
    Controls.Add(list);
    rows=new Button[labels.Length];
    int rowWidth=list.Width-(labels.Length>6?SystemInformation.VerticalScrollBarWidth:0);
    for(int i=0;i<rows.Length;i++){
     int index=i;
     var row=new Option{host=owner,Text=labels[i],AccessibleName=labels[i],symbol=icons==null?"":icons[i],
      chosen=i==selected,Cursor=Cursors.Hand,Bounds=new Rectangle(0,i*h,rowWidth,h),TabIndex=i};
     row.Click+=delegate{Dismiss();choose(index);};
     row.GotFocus+=delegate{focused=index;row.Invalidate();};
     rows[i]=row;list.Controls.Add(row);
    }
    focused=Math.Max(0,selected);
    if(labels.Length>6)form.StyleScroll(list);
   }
   internal void Open(){
    form.Controls.Add(this);BringToFront();
    form.Deactivate+=LeaveForm;form.Resize+=LeaveForm;form.FormClosed+=FormDone;
    Application.AddMessageFilter(this);
    rows[focused].Focus();
   }
   void LeaveForm(object sender,EventArgs args){Dismiss();}
   void FormDone(object sender,FormClosedEventArgs args){Dismiss();}
   internal void Dismiss(){
    if(closed)return;
    closed=true;Application.RemoveMessageFilter(this);
    form.Deactivate-=LeaveForm;form.Resize-=LeaveForm;form.FormClosed-=FormDone;
    form.popup=null;
    Hide();
    if(!form.IsDisposed&&!form.Disposing)AnchorButton.Focus();
    Dispose();
   }
   public bool PreFilterMessage(ref Message msg){
    if(closed)return false;
    if(msg.Msg==0x201||msg.Msg==0x204||msg.Msg==0xA1||msg.Msg==0x207){
     if(!RectangleToScreen(ClientRectangle).Contains(Cursor.Position)){
      bool anchor=AnchorButton.RectangleToScreen(AnchorButton.ClientRectangle).Contains(Cursor.Position);
      Dismiss();return anchor;
     }
    }
    if(msg.Msg==0x100){
     if(msg.WParam.ToInt32()==(int)Keys.Enter){rows[focused].PerformClick();return true;}
     Keys key=(Keys)msg.WParam.ToInt32();
     if(key==Keys.Escape||key==Keys.Tab){Dismiss();return key==Keys.Escape;}
     if(key==Keys.Up||key==Keys.Down||key==Keys.Home||key==Keys.End){
      int next=key==Keys.Home?0:key==Keys.End?rows.Length-1:(focused+rows.Length+(key==Keys.Down?1:-1))%rows.Length;
      rows[next].Focus();return true;
     }
    }
    return false;
   }
   protected override void OnPaint(PaintEventArgs e){
    base.OnPaint(e);
    e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
    using(var p=new Pen(form.line,Math.Max(1f,form.scale)))
    using(var path=Round(1,1,Width-3,Height-3,form.P(14)))e.Graphics.DrawPath(p,path);
   }
  }
  sealed class Option:Button {
   internal MainForm host;
   internal bool chosen;
   internal string symbol;
   bool over;
   public Option(){SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);}
   protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
   protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
   protected override void OnPaint(PaintEventArgs e){
    var g=e.Graphics;var f=host;
    g.Clear(f.card);g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(f.scale,f.scale);
    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    int w=(int)(Width/f.scale),h=(int)(Height/f.scale);
    bool focus=Focused&&ShowFocusCues;
    if(over||chosen||focus){
     Color fill=chosen?Mix(f.card,f.mint,over?.21f:.13f):f.field;
     Box(g,1,1,w-3,h-3,9,fill,focus?f.mint:fill);
    }
    if(symbol!="")Glyph(g,symbol,12,(h-18)/2,18,chosen?f.mint:f.dim);
    int x=symbol==""?13:41;
    Txt(g,Text,x,0,w-x-33,h,14,chosen?f.mint:f.ink,chosen);
    if(chosen)using(var pen=new Pen(f.mint,2){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
     Stroke(g,pen,w-25,h/2,w-21,h/2+4,w-13,h/2-5);
   }
  }
 }
}
