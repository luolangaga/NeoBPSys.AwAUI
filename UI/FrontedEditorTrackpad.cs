using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Frontend;

namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
 sealed partial class NativeFrontedEditor
 {
  bool liveBurstActive;
  double liveLeft,liveTop,liveScale,baseLeft,baseTop,baseScale;
  int liveCommitGen;
  long lastPinchMs;
  double pinchLastScale=1;
  FrontedLayout? lastLiveLayout;

  internal double ProofPanX=>panX.Peek();
  internal double ProofPanY=>panY.Peek();
  internal double ProofEffectiveScale=>EffectiveScale(document.Layout);

  void EnsureLiveInit(FrontedLayout layout)
  {
   lastLiveLayout=layout;
   if(liveBurstActive)return;
   liveBurstActive=true;
   double baseScale0=Math.Max(0.05,EffectiveScale(layout));
   double paneW=layout.CanvasWidth*baseScale0,paneH=layout.CanvasHeight*baseScale0;
   baseScale=baseScale0;
   baseLeft=(previewWidth.Peek()-paneW)/2+panX.Peek();
   baseTop=(previewHeight.Peek()-paneH)/2+panY.Peek();
   liveLeft=baseLeft;liveTop=baseTop;liveScale=baseScale;
  }

  void ApplyLiveTransform()
  {
   if(stageRef.Current is not {} stage)return;
   double ratio=baseScale>1e-6?liveScale/baseScale:1;
   double tx=liveLeft-baseLeft,ty=liveTop-baseTop;
   stage.SetStyleOverride("transform-origin","0% 0%");
   stage.SetStyleOverride("transform",Css($"translate({tx}px,{ty}px) scale({ratio})"));
   Root?.Host?.RequestFrame();
  }

  void ScheduleLiveCommit(bool immediate=false)
  {
   int gen=++liveCommitGen;
   var dispatcher=Root?.Host?.Dispatcher;
   if(dispatcher is null){FlushLiveCommit();return;}
   _=Task.Run(async()=>
   {
    if(!immediate)await Task.Delay(90);
    dispatcher.Post(()=>{if(gen==liveCommitGen)FlushLiveCommit();});
   });
  }

  void FlushLiveCommit()
  {
   liveCommitGen++;
   if(!liveBurstActive)return;
   liveBurstActive=false;
   stageRef.Current?.SetStyleOverride("transform","none");
   double targetScale=Math.Clamp(liveScale,0.25,4.0);
   // Stage committed left = (previewWidth - paneW_new)/2 + newPanX, so newPanX = liveLeft - (previewWidth - paneW_new)/2.
   double paneWNew=LastLiveCanvasWidth*targetScale,paneHNew=LastLiveCanvasHeight*targetScale;
   double newPanX=liveLeft-(previewWidth.Peek()-paneWNew)/2;
   double newPanY=liveTop-(previewHeight.Peek()-paneHNew)/2;
   bool scaleChanged=lastLiveLayout is not null&&Math.Abs(targetScale-EffectiveScale(lastLiveLayout))>1e-5;
   Reactive.Batch(()=>
   {
    if(scaleChanged){fitZoom.Value=false;manualZoom.Value=targetScale;}
    panX.Value=newPanX;panY.Value=newPanY;
   });
   Root?.Host?.RequestFrame();
  }

  double LastLiveCanvasWidth{get;set;}=1;
  double LastLiveCanvasHeight{get;set;}=1;

  void ApplyLivePan(double moveX,double moveY,FrontedLayout layout)
  {
   EnsureLiveInit(layout);
   LastLiveCanvasWidth=layout.CanvasWidth;LastLiveCanvasHeight=layout.CanvasHeight;
   liveLeft+=moveX;liveTop+=moveY;
   ApplyLiveTransform();
   ScheduleLiveCommit();
  }

  void ApplyLiveZoomAt(double factor,double px,double py,FrontedLayout layout)
  {
   if(!double.IsFinite(factor)||factor<=0)return;
   EnsureLiveInit(layout);
   LastLiveCanvasWidth=layout.CanvasWidth;LastLiveCanvasHeight=layout.CanvasHeight;
   double newScale=Math.Clamp(liveScale*factor,0.25,4.0);
   double rr=liveScale>1e-6?newScale/liveScale:1;
   liveLeft=px-(px-liveLeft)*rr;
   liveTop=py-(py-liveTop)*rr;
   liveScale=newScale;
   ApplyLiveTransform();
   ScheduleLiveCommit();
  }

  (double X,double Y) ViewportLocal(FrontedLayout layout,double x,double y,bool fallbackCenter)
  {
   if(viewportRef.Current?.GetBoundingClientRect() is not {} r||r.Width<=0||r.Height<=0)return (0,0);
   double lx=x-r.Left,ly=y-r.Top;
   if(fallbackCenter&&(lx<0||ly<0||lx>r.Width||ly>r.Height))return (r.Width/2,r.Height/2);
   return (lx,ly);
  }

  void OnCanvasWheel(WheelEvent e)
  {
   if(activePointer!=null)return;
   var layout=document.Layout;
   if(e.Modifiers.HasFlag(KeyModifiers.Control))
   {
    e.PreventDefault();e.StopPropagation();
    // Platform touchpad pinch dispatches OnPinch and may also emit Ctrl+wheel; avoid double zoom.
    if(Environment.TickCount64-lastPinchMs<150)return;
    double factor=Math.Clamp(Math.Exp(Math.Clamp(-e.DeltaY,-160,160)*(e.IsPrecise?0.005:0.002)),0.8,1.25);
    var (px,py)=ViewportLocal(layout,e.Position.X,e.Position.Y,true);
    ApplyLiveZoomAt(factor,px,py,layout);
    return;
   }
   double dx=e.DeltaX,dy=e.DeltaY;
   if((e.Modifiers&KeyModifiers.Shift)!=0&&!e.IsPrecise&&dx==0){dx=dy;dy=0;}
   if(Math.Abs(dx)<1e-3&&Math.Abs(dy)<1e-3)return;
   e.PreventDefault();e.StopPropagation();
   ApplyLivePan(-dx,-dy,layout);
  }

  void OnCanvasPinch(PinchEvent e)
  {
   if(activePointer!=null)return;
   e.PreventDefault();e.StopPropagation();
   lastPinchMs=Environment.TickCount64;
   var layout=document.Layout;
   if(e.Phase==GesturePhase.Started)
   {
    pinchLastScale=e.Scale>0.01?e.Scale:1.0;
    EnsureLiveInit(layout);
    LastLiveCanvasWidth=layout.CanvasWidth;LastLiveCanvasHeight=layout.CanvasHeight;
    return;
   }
   var (px,py)=ViewportLocal(layout,e.Focus.X,e.Focus.Y,true);
   if(e.Phase==GesturePhase.Changed)
   {
    double ratio=1;
    if(e.Scale>0.01&&pinchLastScale>0.01&&Math.Abs(e.Scale-pinchLastScale)>1e-5)
    {
     ratio=e.Scale/pinchLastScale;pinchLastScale=e.Scale;
    }
    else if(Math.Abs(e.DeltaScale)>1e-5)ratio=1+e.DeltaScale;
    ratio=Math.Clamp(ratio,0.6,1.6);
    if(Math.Abs(ratio-1)>1e-5)ApplyLiveZoomAt(ratio,px,py,layout);
    else ScheduleLiveCommit();
   }
   else if(e.Phase is GesturePhase.Ended or GesturePhase.Cancelled)
   {
    FlushLiveCommit();
   }
  }
 }
}
