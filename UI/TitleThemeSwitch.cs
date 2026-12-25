// Adapted from the upstream GPL-3.0 ToggleButtonGorgeousThemeSwitchStyle / ToggleButtonAttach; keep the original project licensing.
using AwAUI;
using AwAUI.UI;
using AwAUI.Css;
using AwAUI.Svg;
using AwAUI.Platform;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    readonly Ref<Element> titleToolbarRef=new();
    TitleThemeSwitch? titleThemeSwitch;
    bool TitleToolbarHit(Point point)
    {
        if(titleToolbarRef.Current is not {} toolbar||!toolbar.IsAttached)return false;
        var r=toolbar.GetBoundingClientRect();
        return point.X>=r.Left&&point.X<r.Right&&point.Y>=r.Top&&point.Y<r.Bottom;
    }
sealed class TitleThemeSwitch(MainView owner):Component
{
    readonly State<bool> expanded=new(false);
    int foldGeneration,toggleGeneration; public int Builds{get;private set;}
    
    static readonly SvgDocument Star=SvgDocument.Parse("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 100 100'><path fill='white' d='M100,50 C72.38589,50 50,72.38589 50,100 C50,72.38589 27.61411,50 0,50 C27.61411,50 50,27.61411 50,0 C50,27.61411 72.38589,50 100,50 z'/></svg>");
    static readonly SvgDocument Cloud1=SvgDocument.Parse("<svg xmlns='http://www.w3.org/2000/svg' viewBox='154.99571 288.94564 371.80959 176.73615' preserveAspectRatio='xMidYMid slice'><path fill='white' fill-opacity='.5333' d='M158.99223,453.55724 C169.78284,423.31232 203.15378,392.41965 241.59875,404.12313 261.99875,383.72313 299.3,391.57463 305.3,392.77701 330.15525,362.39707 353.16314,370.00505 368.58869,378.91567 370.80287,377.8725 376.53823,377.01298 381.06677,376.82559 387.43795,354.90123 410.63981,354.27147 420.4351,355.75324 432.85079,341.48144 440.27525,342.83843 451.87985,342.32945 457.75133,307.27233 472.82215,288.94564 509.06064,292.16184 512.31051,292.45027 525.93938,292.61638 525.93938,292.61638 525.90428,295.34879 526.73875,460.86787 526.8053,465.68179 L154.99571,465.6552 z'/></svg>");
    static readonly SvgDocument Cloud2=SvgDocument.Parse("<svg xmlns='http://www.w3.org/2000/svg' viewBox='154.99571 292.1765 375.93052 173.50529' preserveAspectRatio='xMidYMid slice'><path fill='white' d='M158.99223,453.55724 C169.78284,423.31232 203.15378,392.41965 241.59875,404.12313 261.99875,383.72313 299.3,391.57463 305.3,392.77701 337.22357,353.75764 390.50003,373.43798 398.90003,384.97667 412.50003,378.21261 430.04088,381.41688 430.04088,381.41688 436.82018,362.13027 456.18064,352.96024 465.00342,351.59457 460.57167,304.02021 510.55723,292.35177 521.33687,292.25901 530.92623,292.1765 525.93938,292.61638 525.93938,292.61638 525.90428,295.34879 526.73875,460.86787 526.8053,465.68179 L154.99571,465.6552 z'/></svg>");
    static readonly (double X,double Y,double S,string Key)[] Stars=[(11.5,26.5,5,""),(24.635,26.5,5,"3"),(44.5,29.5,5,""),(20.635,5.5,7,"1"),(48.5,10,7,"2"),(32.315,12.5,3,""),(23.635,18,3,""),(33.999,24,3,""),(47,22.5,3,""),(39.481,7.997,3,""),(10,11,3,"")];
    static string Pos(double x,double y,double w,double h)=>FormattableString.Invariant($"position:absolute;left:{x*.55:F3}px;top:{y*.55:F3}px;width:{w*.55:F3}px;height:{h*.55:F3}px;");
    static Node SvgAt(SvgDocument svg,double x,double y,double w,double h,string cls="")=>new Svg(svg){Class=cls,Style=Pos(x,y,w,h)};
    static Node Disk(double x,double y,double w,double h,string fill,string cls="")=>new Div{Class=cls,Style=Pos(x,y,w,h)+"border-radius:50%;background:"+fill+";"};
    void Hover(){foldGeneration++;expanded.Value=true;}
    void Leave(){int epoch=++foldGeneration;var dispatcher=Root?.Host?.Dispatcher;_=Task.Run(async()=>{await Task.Delay(1000);dispatcher?.Post(()=>{if(foldGeneration==epoch)expanded.Value=false;});});}
    void Toggle(){toggleGeneration++;owner.ToggleTheme();}
    protected override void OnMount(){if(Root?.Host is {} host&&!host.Pipeline.StyleEngine.StyleSheets.Any(x=>ReferenceEquals(x.Sheet,Sheet)))host.AddStyleSheet(Sheet);}
    protected override void OnUnmount(){foldGeneration++;}
    protected override Node Build()
    {
        Builds++;
        bool d=owner.dark.Value,e=expanded.Value;
        var stars=new Div{Class="nt-stars",Children=[..Stars.Select(x=>SvgAt(Star,x.X,x.Y,x.S,x.S,"nt-star"+x.Key))]};
        var moon=new Div{Class="nt-moon",Children=[Disk(5,15,10,10,"#9A9FB2"),Disk(12,5,6,6,"#9A9FB2"),Disk(20,18,7,7,"#9A9FB2")]};
        var thumb=new Div{Class="nt-thumb",Children=[moon,new Div{Class="nt-shine"}]};
        var foldedDisk=new Div{Class="nt-closed-icon",Children=[new Div{Class="nt-closed-craters",Children=[Disk(5,15,10,10,"#9A9FB2"),Disk(12,5,6,6,"#9A9FB2"),Disk(20,18,7,7,"#9A9FB2")]},new Div{Class="nt-shine"}]};
        return new global::AwAUI.UI.Button{Id="TitleThemeTrack",Class="nt-track fwtb-button"+(d?" nt-dark":" nt-light")+(e?" nt-open":" nt-fold")+(toggleGeneration>0?" nt-toggled":""),Attributes={{"role","switch"},{"aria-checked",d?"true":"false"},{"aria-label","Theme"},{"tabindex","0"}},OnPointerEnter=_=>Hover(),OnPointerLeave=_=>Leave(),OnClick=e=>{e.StopPropagation();Toggle();},
            Children=[new Div{Class="nt-inner",Children=[stars,SvgAt(Cloud1,2,2,101,47,"nt-cloud1"),SvgAt(Cloud2,2,8,100,40,"nt-cloud2"),
                    Disk(0,-19.5,79,79,"#ffffff11","nt-glow1"),Disk(0,-13.5,67,67,"#ffffff22","nt-glow2"),Disk(0,-7.5,55,55,"#ffffff22","nt-glow3"),thumb]},new Div{Class="nt-closed",Children=[foldedDisk]}]};
    }
    static readonly StyleSheet Sheet=StyleSheet.Parse(Css);
    public const string Css="""
.app > .fwtb > .fwtb-lane{flex:1 1 0;max-width:none;}.app > .fwtb > .fwtb-spacer{display:none;}.app > .fwtb{padding-right:108px!important;}
.nt-track.fwtb-button {position:relative;margin:0 10px 0 0;padding:0;min-width:0;min-height:0;border:0;background:transparent;box-shadow:none; width:22.55px;height:22px;flex:none;border-radius:11px;overflow:hidden;cursor:pointer;transition:width 500ms cubic-bezier(.42,0,.58,1);}
.nt-track.fwtb-button.nt-light.nt-fold{width:23.1px;}
.nt-track.fwtb-button.nt-open{width:55px;}
.nt-inner {position:absolute;width:55px;height:22px;background:#4685C0;border-radius:11px;overflow:hidden;transition:transform 500ms cubic-bezier(.42,0,.58,1),background-color 600ms ease-out,opacity 200ms ease-out;}
.nt-track.fwtb-button:hover,.nt-track.fwtb-button:active{background:transparent;}
.nt-dark .nt-inner{background:#171E33;}
.nt-open .nt-inner{box-shadow:inset 0 0 0 .4px #5c6170aa,inset 0 .6px 1.4px #0005;}
.nt-dark.nt-fold .nt-inner{transform:translateX(-32.45px);}
.nt-fold .nt-inner{opacity:0;}
.nt-closed{position:absolute;left:0;top:0;width:22.55px;height:22px;border-radius:11px;background:#4685C0;opacity:1;transition:opacity 200ms ease-out;background-color 600ms;}
.nt-dark .nt-closed{background:#171E33;}
.nt-open .nt-closed{opacity:0;pointer-events:none;}
.nt-closed-icon{position:absolute;left:2.2px;top:1.925px;width:18.15px;height:18.15px;border-radius:50%;overflow:hidden;background:#F3C62B;box-shadow:1px 1px 3px #2229;}
.nt-dark .nt-closed-icon{background:#C4C9D4;}
.nt-closed-craters{position:absolute;inset:0;opacity:0;transition:opacity 200ms ease-out;}
.nt-dark .nt-closed-craters{opacity:1;}
.nt-stars{position:absolute;inset:0;transform:translateY(-19.8px);transition:transform 600ms cubic-bezier(.42,0,.58,1),opacity 600ms ease-out;}
.nt-dark .nt-stars{transform:translateY(0);}
.nt-cloud1,.nt-cloud2,.nt-glow1,.nt-glow2,.nt-glow3{transition:transform 600ms cubic-bezier(.42,0,.58,1),opacity 600ms ease-out;}
.nt-dark .nt-cloud1{transform:translateY(18.7px);opacity:0;}
.nt-dark .nt-cloud2{transform:translateY(14.3px);opacity:0;}
.nt-light .nt-glow1{transform:translateX(-10.45px);}
.nt-light .nt-glow2{transform:translateX(-7.15px);}
.nt-light .nt-glow3{transform:translateX(-3.85px);}
.nt-dark .nt-glow1{transform:translateX(11.55px);}
.nt-dark .nt-glow2{transform:translateX(18.15px);}
.nt-dark .nt-glow3{transform:translateX(24.75px);}
.nt-thumb{position:absolute;width:18.15px;height:18.15px;left:0;top:1.925px;border-radius:50%;overflow:hidden;background:#F3C62B;box-shadow:1px 1px 3px #2229;transform:translateX(2.2px);transition:transform 600ms cubic-bezier(.42,0,.58,1),opacity 600ms ease-out;}
.nt-dark .nt-thumb{transform:translateX(34.65px);background:#C4C9D4;}
.nt-dark.nt-open.nt-toggled .nt-thumb{animation:nt-to-moon 1500ms both;}
.nt-light.nt-open.nt-toggled .nt-thumb{animation:nt-to-sun 1500ms both;}
@keyframes nt-to-moon{0%{transform:translateX(2.2px);animation-timing-function:cubic-bezier(.42,0,.58,1)}40%{transform:translateX(36.3px);animation-timing-function:ease-out}100%{transform:translateX(34.65px)}}
@keyframes nt-to-sun{0%{transform:translateX(34.65px);animation-timing-function:cubic-bezier(.42,0,.58,1)}40%{transform:translateX(1.1px);animation-timing-function:ease-out}100%{transform:translateX(2.2px)}}
.nt-moon{position:absolute;inset:0;border-radius:50%;background:#C4C9D4;transform:translateX(18.7px);transition:transform 600ms cubic-bezier(.42,0,.58,1),opacity 600ms ease-out;}
.nt-dark .nt-moon{transform:translateX(0);}
.nt-shine{position:absolute;inset:0;border-radius:50%;box-shadow:inset 0.6px 0.6px 0.8px #fffd,inset -0.5px -0.5px 0.8px #0006;}
.nt-track.nt-dark.nt-toggled .nt-star1{animation:nt-twinkle 1200ms 1300ms both;}
.nt-track.nt-dark.nt-toggled .nt-star2{animation:nt-twinkle 1200ms 1600ms both;}
.nt-track.nt-dark.nt-toggled .nt-star3{animation:nt-twinkle 1100ms 2000ms both;}
@keyframes nt-twinkle{0%{transform:scale(1)}50%{transform:scale(0)}100%{transform:scale(1)}}
@media(prefers-reduced-motion:reduce){.nt-track,.nt-inner,.nt-stars,.nt-thumb,.nt-moon,.nt-cloud1,.nt-cloud2,.nt-glow1,.nt-glow2,.nt-glow3,.nt-star1,.nt-star2,.nt-star3{animation:none!important;transition:none!important;}}
""";
}
}




