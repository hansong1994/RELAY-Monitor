using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Relay {
    internal partial class Main {
        internal sealed partial class Terminal {
            // Both outlines, the ceramic face and WPF hit testing use the same
            // geometry. Redrawing a moving edge must not remeasure the menu.
            sealed class ArcSurface : FrameworkElement {
                static readonly Pen bevel=Stroke(B("#E42A2D2D"),4);
                static readonly Pen glow=Stroke(Yellow,6);
                static readonly Pen shadowEdge=Stroke(B("#98C9D0CD"),1);
                static readonly Brush shadow=B("#99212929");
                readonly Pen border;
                readonly Brush fill,highlight,relief;
                internal Geometry outline,back;
                internal bool hot;
                static Pen Stroke(Brush brush,double width){
                    var pen=new Pen(brush,width){LineJoin=PenLineJoin.Round};
                    pen.Freeze();return pen;
                }
                internal ArcSurface(Brush edge,Brush fill,Brush highlight,Brush relief){
                    this.fill=fill;this.highlight=highlight;this.relief=relief;
                    border=Stroke(edge,6);
                }
                protected override void OnRender(DrawingContext dc){
                    if(outline==null)return;
                    dc.DrawGeometry(shadow,shadowEdge,back);
                    dc.DrawGeometry(null,hot?glow:border,outline);
                    dc.DrawGeometry(null,bevel,outline);
                    dc.DrawGeometry(hot?highlight:fill,null,outline);
                    if(relief!=null){
                        dc.PushOpacity(.22);dc.DrawGeometry(relief,null,outline);dc.Pop();
                    }
                }
            }

            sealed class ArcCard {
                internal readonly Button key;
                internal readonly ArcSurface surface;
                internal Button remove;
                readonly TranslateTransform position=new TranslateTransform(),glyph=new TranslateTransform(),
                    title=new TranslateTransform(),detail=new TranslateTransform();
                readonly double iconY,textY,width,height;

                internal ArcCard(Terminal menu,bool east,string name,string label,Action run,FrameworkElement icon,
                                 Brush fill,Brush edge,Brush relief=null,bool striped=false){
                    width=east?TileW:PortWidth;height=east?TileH:PortHeight;
                    iconY=east?22:28;textY=east?49:61;
                    var body=new Grid{Width=width,Height=height};
                    surface=Add(body,new ArcSurface(edge,fill,east?Yellow:White,relief));
                    var face=Add(body,new Grid{IsHitTestVisible=false});
                    var symbol=At(face,new Grid{RenderTransform=glyph},0,iconY-24,width,48);
                    Add(symbol,icon);
                    double font=east?(label.Length>4?11.5:13.5):16;
                    var text=At(face,Center(T(label,font,Ink,true)),5,textY-12,width-10,24);
                    TextOptions.SetTextFormattingMode(text,TextFormattingMode.Ideal);
                    text.RenderTransform=title;
                    if(striped)At(face,Stripes(12,3,B("#A0343739")),0,7,12,3).RenderTransform=detail;
                    key=menu.PortAction(name,run,body,face,active=>{
                        surface.hot=active;surface.InvalidateVisual();
                    });
                    key.RenderTransform=position;
                }

                internal void Place(Track track,Track rear,double top,double xOrigin){
                    double center=track.Middle(top+height*.5),x=center-width*.5;
                    position.X=x-xOrigin;
                    surface.outline=track.Key(top,height,x,top);
                    surface.back=rear.Key(top+6,height,x,top);
                    surface.InvalidateVisual();
                    glyph.X=track.Middle(top+iconY)-center;
                    title.X=track.Middle(top+textY)-center;
                    detail.X=track.L(top+8)-x+4;
                    if(remove!=null)((TranslateTransform)remove.RenderTransform).X=track.R(top+8)-xOrigin-13;
                }
            }
        }
    }
}
