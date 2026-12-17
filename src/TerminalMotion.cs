using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Relay {
    internal partial class Main {
        internal sealed partial class Terminal {
            readonly TranslateTransform markerShift=new TranslateTransform(),dialShift=new TranslateTransform();
            readonly TranslateTransform readoutShift=new TranslateTransform();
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
                pitch.Angle=RestPitch-offset.Y*2.4;
                Shift(markerShift,-3.8);
                Shift(dialShift,2);
                Shift(readoutShift,8);
                if(railRows.Count==0)return;
                projection=new Projection(pitch.Angle,yaw.Angle);
                ProjectGuides();
                ProjectPort();
                ProjectDock();
                ProjectRailClip();
                SetRail(railPosition);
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
            void RevealLayer(Grid part,TranslateTransform drift,double y,int delay){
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
                int start=drift==dialShift?0:delay;
                shift.BeginAnimation(TranslateTransform.YProperty,Transition(y,0,230,start));
                part.BeginAnimation(OpacityProperty,Transition(0,(double)part.GetAnimationBaseValue(OpacityProperty),165,delay));
            }
            void StartScene(){
                RestCamera();
                RevealLayer(mapArt,dialShift,24,0);
                RevealLayer(pieces,markerShift,16,120);
                RevealLayer(PortLayer,dialShift,24,100);
                RevealLayer(RailLayer,dialShift,24,135);
                RevealLayer(instruments,readoutShift,-11,151);
                RevealLayer(dock,dialShift,24,120);
                // A single entrance transform keeps projected edges attached
                // even during the first and last frames of the animation.
                if(Motion){
                    var open=new ScaleTransform(1,1,HubX,HubY);
                    canvas.RenderTransform=open;
                    open.BeginAnimation(ScaleTransform.ScaleYProperty,Transition(.81,1,315));
                }
            }
            void CollapseMenu(){
                if(!Motion||drawer.IsVisible){Dismiss();return;}
                if(collapsing)return;
                collapsing=true;
                canvas.IsHitTestVisible=false;
                StopCamera();
                var open=canvas.RenderTransform as ScaleTransform;
                var fold=new ScaleTransform(1,1,HubX,HubY);
                canvas.RenderTransform=fold;
                fold.BeginAnimation(ScaleTransform.ScaleYProperty,Transition(open==null?1:open.ScaleY,.83,155));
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
