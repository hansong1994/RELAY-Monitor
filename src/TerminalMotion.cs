using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;

namespace Relay {
    internal partial class Main {
        internal sealed partial class Terminal {
            readonly TranslateTransform portShift=new TranslateTransform(),railShift=new TranslateTransform();
            readonly TranslateTransform markerShift=new TranslateTransform(),dialShift=new TranslateTransform();
            readonly TranslateTransform readoutShift=new TranslateTransform(),dockShift=new TranslateTransform();
            readonly Stopwatch stepClock=new Stopwatch();
            Vector aim,offset,speed;
            bool trackingCamera,collapsing;

            // Preserve the Explorer-owned native taskbar window across style
            // changes. Only its WPF scene needs to be replaced.
            void ClearScene(){
                StopScene();
                foreach(var g in new[]{canvas,scenery,mapArt,home,drawer,pins,identity,stats,pieces,
                                      instruments,dock,PortLayer,RailLayer})g.Children.Clear();
                searchFrame.CornerRadius=new CornerRadius(0);
                searchFrame.BorderThickness=new Thickness(1,1,1,2);
                chart=null;
            }
            void AimCamera(object sender,MouseEventArgs e){
                if(!orbit||!IsVisible||!IsActive||host.terminal!=this||!Motion||flyout!=null||collapsing||home.Visibility!=Visibility.Visible||
                    e.LeftButton==MouseButtonState.Pressed)return;
                var p=e.GetPosition(canvas);
                AimAt(new Vector((p.X-W/2)/(W/2),(p.Y-D/2)/(D/2)));
            }
            void AimAt(Vector target){
                if(!Motion||collapsing||host.terminal!=this||!IsVisible)return;
                aim=target;
                if(trackingCamera||(aim-offset).Length<.002)return;
                stepClock.Restart();
                trackingCamera=true;
                CompositionTarget.Rendering+=Pan;
            }
            void Pan(object sender,EventArgs e){
                if(!Motion||!IsVisible||host.terminal!=this||flyout!=null||home.Visibility!=Visibility.Visible){
                    RestCamera();return;
                }
                double dt=Math.Min(.06,stepClock.Elapsed.TotalSeconds);
                stepClock.Restart();
                // Substep the damped spring, keeping its response independent
                // of refresh rate and bounded after a stalled UI thread.
                while(dt>0){
                    double t=Math.Min(.008,dt);
                    speed+=((aim-offset)*187-speed*23)*t;
                    offset+=speed*t;dt-=t;
                }
                if((aim-offset).Length<.0015&&speed.Length<.014){
                    offset=aim;speed=new Vector();
                    StopCamera();
                }
                Project();
            }
            void Project(){
                yaw.Angle=offset.X*3.3;
                pitch.Angle=-13-offset.Y*2.4;
                Shift(markerShift,-3.8);
                Shift(dialShift,2);
                Shift(portShift,5);
                Shift(railShift,5);
                Shift(dockShift,6);
                Shift(readoutShift,8);
            }
            void Shift(TranslateTransform transform,double depth){
                transform.X=offset.X*depth;transform.Y=offset.Y*depth*.62;
            }
            void StopCamera(){
                if(trackingCamera)CompositionTarget.Rendering-=Pan;
                trackingCamera=false;stepClock.Stop();
            }
            void RestCamera(){
                StopCamera();
                aim=offset=speed=new Vector();Project();
            }
            static DoubleAnimationUsingKeyFrames Transition(double value,double end,int ms,int delay=0){
                // Hold the first frame from t=0. A delayed BeginTime would
                // otherwise flash the fully visible layer before its entrance.
                var frames=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
                frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(value,TimeSpan.Zero));
                if(delay>0)frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(value,TimeSpan.FromMilliseconds(delay)));
                frames.KeyFrames.Add(new EasingDoubleKeyFrame(end,TimeSpan.FromMilliseconds(ms+delay),
                    new CubicEase{EasingMode=EasingMode.EaseOut}));
                return frames;
            }
            void RevealLayer(Grid part,TranslateTransform drift,double x,double y,int delay){
                var shift=new TranslateTransform();
                var group=new TransformGroup();group.Children.Add(drift);group.Children.Add(shift);
                part.RenderTransform=group;
                if(!Motion)return;
                // Hit-test the resting controls, never a transparent travelling
                // button. The base value (including edit mode) wins afterwards.
                var lockout=new BooleanAnimationUsingKeyFrames{
                    Duration=TimeSpan.FromMilliseconds(delay+112),FillBehavior=FillBehavior.Stop};
                lockout.KeyFrames.Add(new DiscreteBooleanKeyFrame(false,TimeSpan.Zero));
                part.BeginAnimation(IsHitTestVisibleProperty,lockout);
                shift.BeginAnimation(TranslateTransform.XProperty,Transition(x,0,230,delay));
                shift.BeginAnimation(TranslateTransform.YProperty,Transition(y,0,230,delay));
                part.BeginAnimation(OpacityProperty,Transition(0,(double)part.GetAnimationBaseValue(OpacityProperty),165,delay));
            }
            void StartScene(){
                RestCamera();
                RevealLayer(mapArt,dialShift,0,24,0);
                RevealLayer(pieces,markerShift,0,16,120);
                RevealLayer(PortLayer,portShift,72,0,100);
                RevealLayer(RailLayer,railShift,-64,0,135);
                RevealLayer(instruments,readoutShift,0,-11,151);
                RevealLayer(dock,dockShift,0,38,120);
                if(Motion)pitch.BeginAnimation(AxisAngleRotation3D.AngleProperty,Transition(-52,-13,350));
            }
            void CollapseMenu(){
                if(!Motion||drawer.IsVisible){Dismiss();return;}
                if(collapsing)return;
                collapsing=true;
                canvas.IsHitTestVisible=false;
                StopCamera();
                pitch.BeginAnimation(AxisAngleRotation3D.AngleProperty,Transition(pitch.Angle,-46,154));
                var close=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(155));
                close.Completed+=delegate{if(collapsing&&!dismissed&&host.terminal==this)Dismiss();};
                canvas.BeginAnimation(OpacityProperty,close);
            }
            void StopScene(){
                collapsing=false;
                canvas.IsHitTestVisible=true;
                canvas.BeginAnimation(OpacityProperty,null);
                canvas.RenderTransform=Transform.Identity;
                if(!orbit)return;
                StopRail();
                pitch.BeginAnimation(AxisAngleRotation3D.AngleProperty,null);
                RestCamera();
                foreach(var g in new[]{mapArt,pieces,PortLayer,RailLayer,instruments,dock}){
                    g.BeginAnimation(OpacityProperty,null);
                    g.BeginAnimation(IsHitTestVisibleProperty,null);
                    g.RenderTransform=Transform.Identity;
                }
            }
        }
    }
}
