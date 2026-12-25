using AwAUI;
using AwAUI.UI;
using neo_bpsys_wpf.Core.Events;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using F=AwA.FluentUI;

namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    // Original TalentPage stores visibility in SharedData (also the behavior event authority).
    public bool MatchTraitVisible=>shared.IsTraitVisible;
    static readonly (TraitType Type,string Label)[] DataTraits=
        [(TraitType.Listen,"聆听"),(TraitType.Abnormal,"失常"),(TraitType.Excitement,"兴奋"),(TraitType.Patroller,"巡视者"),
         (TraitType.Teleport,"传送"),(TraitType.Peeper,"窥视者"),(TraitType.Blink,"闪现"),(TraitType.Warp,"移形")];
    bool TalentGuidanceHighlighted(bool hunter)
    {
        var snapshot=guidance.GetRuntimeSnapshot();
        return snapshot.IsStarted&&snapshot.CurrentAction==(hunter?GameAction.PickHunTalent:GameAction.PickSurTalent);
    }
    string TalentButtonStyle(bool selected,bool highlighted)
    {
        // WPF's original card has 50-DIP controls with a thin visible outline.
        // Preserve the Fluent control's native checked accent fill and focus outline.
        return "width:50px;height:50px;padding:4px;border-radius:4px;"+
            (!selected?(dark.Value?"border:1px solid #454545;":"border:1px solid #d0d0d0;"):"")+
            (highlighted?"box-shadow:0 0 15px #ffd700cc;":"");
    }
    Node DataTalents(Player p,bool hunter,bool highlighted)
    {
        var t=p.Talent;string slot=hunter?"Hun":game.SurPlayerList.IndexOf(p).ToString();
        Node Toggle(string label,string file,bool value,Action<bool> assign)=>new F.ToggleButton{
            Id=$"Talent-{slot}-{file}",IsChecked=value,Style=TalentButtonStyle(value,highlighted),
            AriaLabel=AppLocale.Text(label),Children=[DataFluentImage(Path.Combine(ResourceRoot,"talent",hunter?"hun":"sur",dark.Value?"white":"black",file+".png"),26,26)],
            IsCheckedChanged=v=>{
                if(v is not bool next||next==value)return;
                // Assign the supplied native state, rather than inverting a mutable live value captured earlier.
                if(!ReferenceEquals(p.Talent,t)||!(hunter?ReferenceEquals(p,game.HunPlayer):game.SurPlayerList.Contains(p)))return;
                assign(next);Refresh();
            }
        };
        Node top,left,right,bottom;
        if(hunter)
        {
            top=Toggle("封闭空间","ConfinedSpace",t.ConfinedSpace,v=>t.ConfinedSpace=v);
            left=Toggle("张狂","Insolence",t.Insolence,v=>t.Insolence=v);
            right=Toggle("底牌","TrumpCard",t.TrumpCard,v=>t.TrumpCard=v);
            bottom=Toggle("挽留","Detention",t.Detention,v=>t.Detention=v);
        }
        else
        {
            top=Toggle("飞轮效应","FlywheelEffect",t.FlywheelEffect,v=>t.FlywheelEffect=v);
            left=Toggle("膝跳反射","KneeJerkReflex",t.KneeJerkReflex,v=>t.KneeJerkReflex=v);
            right=Toggle("回光返照","BorrowedTime",t.BorrowedTime,v=>t.BorrowedTime=v);
            bottom=Toggle("化险为夷","TideTurner",t.TideTurner,v=>t.TideTurner=v);
        }
        var name=DataReadOnly(p.Character?.Name??"","角色名称","width:180px;height:35px;margin:10px 0;");
        name.Class="talent-name";
        return new F.StackPanel(name,
            new F.StackPanel(top,new F.StackPanel(left,right){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=60},bottom)
            {Id=$"Talent-{slot}-Cross"+(highlighted?"-Guidance":""),Style="align-items:center;margin:10px;"})
            {Width=180,Style=hunter?"margin:0 20px 10px 0;":"margin:0 10px 10px 0;"};
    }
    Node DataTraitToggle(TraitType type,string label,bool highlighted)
    {
        var current=game.HunPlayer;
        bool selected=current.Trait.TraitName==type;
        // Original ToggleStyledRadioButton ignores false ConvertBack; the existing controlled
        // Fluent ToggleButton is styled as the same filled radio-like button, not a circular radio.
        return new F.ToggleButton{
            Id="Trait-"+type,AriaLabel=AppLocale.Text(label),
            Children=[new F.StackPanel(DataFluentImage(Path.Combine(ResourceRoot,"trait",dark.Value?"white":"black",type+".png"),50,50),
                Tx(label)){Spacing=5,Style="align-items:center;"}],
            Style="margin:0 10px 10px 0;"+(highlighted?"box-shadow:0 0 15px #ffd700cc;":""),
            IsChecked=selected,IsCheckedChanged=value=>{
                if(!ReferenceEquals(current,game.HunPlayer))return;
                if(value==true&&current.Trait.TraitName!=type)current.Trait=new Trait(type,false);
                // A second click cannot clear or desynchronize the only radio selection.
                Refresh();
            }
        };
    }
    Node TalentPage()=>TalentPageCore(false);
    Node TalentPageCore(bool embedded)=>new TalentPageView(this,embedded);
    // Original GuidanceAutoScrollScope brings the active panel into view once per guidance step.
    // Retain user scrolling afterwards; never force the viewport on every render.
    sealed class TalentPageView(MainView owner,bool embedded):Component
    {
        int pendingScroll=3;
        protected override Node Build()
        {
            _=owner.revision.Value;_=owner.dark.Value;_=owner.locale.Value;
            return owner.BuildTalentPageCore(embedded);
        }
        protected override void OnMount()
        {
            if(Root is {} root)root.LayoutCompleted+=OnLayout;
            owner.guidance.GuidanceStepChanged+=OnGuidanceStep;
            owner.guidance.GuidanceStateChanged+=OnGuidanceState;
        }
        protected override void OnUnmount()
        {
            if(Root is {} root)root.LayoutCompleted-=OnLayout;
            owner.guidance.GuidanceStepChanged-=OnGuidanceStep;
            owner.guidance.GuidanceStateChanged-=OnGuidanceState;
        }
        void OnGuidanceStep(object? sender,GameGuidanceStepChangedEventArgs e)=>pendingScroll=3;
        void OnGuidanceState(object? sender,GameGuidanceStateChangedEventArgs e)=>pendingScroll=3;
        void OnLayout(UIRoot root)
        {
            if(pendingScroll<=0)return;
            pendingScroll--;
            var snapshot=owner.guidance.GetRuntimeSnapshot();
            string? targetId=snapshot.IsStarted?snapshot.CurrentAction switch{
                GameAction.PickSurTalent=>"SurvivorTalentSelector",
                GameAction.PickHunTalent=>"HunterTalentSelector",_=>null}:null;
            if(targetId is null){pendingScroll=0;return;}
            var target=FindTourElement(root.RootElement,e=>e.Id==targetId);
            if(target is null)return;
            var rect=target.GetBoundingClientRect();if(rect.Width<=0||rect.Height<=0)return;
            if(target.GetScrollContainer() is not {} scroll){pendingScroll=0;return;}
            var clip=target.GetClippingRect();if(clip.Height<=0)return;
            pendingScroll=0;
            // Original WPF GuidanceScrollHelper requests an 80-DIP top margin.
            var next=Math.Clamp(scroll.OffsetY+rect.Y-clip.Y-80,0,scroll.MaxOffset.Y);
            if(Math.Abs(next-scroll.OffsetY)>1)_=scroll.ScrollTo(scroll.OffsetX,next);
        }
    }
    Node BuildTalentPageCore(bool embedded)
    {
        var snapshot=guidance.GetRuntimeSnapshot();
        bool surHighlight=snapshot.IsStarted&&snapshot.CurrentAction==GameAction.PickSurTalent,
             hunHighlight=snapshot.IsStarted&&snapshot.CurrentAction==GameAction.PickHunTalent;
        bool visible=shared.IsTraitVisible;
        Node Body(string title,Node picker)=>new F.StackPanel(Tx(title,"title"),picker){Spacing=13};
        var panel=new F.WrapPanel(
            TourTarget(DataCard(Body("求生者天赋",DataWrap(game.SurPlayerList.Select(p=>DataTalents(p,false,surHighlight)).ToArray()))),"SurvivorTalentSelector"),
            TourTarget(DataCard(Body("监管者天赋",DataTalents(game.HunPlayer,true,hunHighlight))),"HunterTalentSelector"),
            TourTarget(DataCard(Body("监管者辅助特质",DataStack(
                new F.ToggleSwitch{Id="IsTraitVisible",IsOn=visible,OnContent=AppLocale.Text("启用"),OffContent=AppLocale.Text("启用"),
                    IsOnChanged=v=>{if(shared.IsTraitVisible==v)return;shared.IsTraitVisible=v;}},
                visible?new F.WrapPanel(DataTraits.Select(t=>DataTraitToggle(t.Type,t.Label,hunHighlight)).ToArray()){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=0}:new F.Border()))),"HunterTraitSelector"))
            {Id="TalentTraitSelectorPanel",Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=0,
             Style=embedded?"":"margin-top:-10px;"};
        return panel;
    }
}
