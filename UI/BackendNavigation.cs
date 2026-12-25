using AwAUI;
using AwAUI.UI;
using F=AwA.FluentUI;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    F.Frame? backendFrame;
    readonly Dictionary<string,BackendPage> backendPages=new(StringComparer.Ordinal);
    BackendPage BackendNode(string id)
    {
        if(!Navigation.Any(x=>x.Id==id))id="home";
        if(!backendPages.TryGetValue(id,out var node))backendPages[id]=node=new(this,id);
        return node;
    }
    Node BackendFrame()
    {
        if(backendFrame is null)
        {
            var initial=BackendNode(page.Peek());
            // The original primary sidebar has no back button. Do not retain unbounded navigation history.
            backendFrame=new F.Frame(initial){IsNavigationStackEnabled=false};
        }
        return backendFrame;
    }
    void GoBackendFrame(string target,bool animate=true)
    {
        if(page.Peek()=="smartbp"&&target!="smartbp")
        {
            // Preview is page-local. Continuous BP is deliberately not cancelled: it can guide other pages.
            previewCaptureCancel?.Cancel();
            capturePreviewImage.Value=null;
            if(previewCaptureContent is {} preview&&ReferenceEquals(modalContent,preview))
            {previewCaptureContent=null;CloseModal();}
        }
        if(backendFrame is null){page.Value=target;return;}
        var node=BackendNode(target);
        if(!ReferenceEquals(backendFrame.Content,node))
            backendFrame.Navigate(node,animate&&pageAnimations.Peek()&&!tourSpotlightOpen.Peek()?F.NavigationTransition.Entrance:F.NavigationTransition.Suppress);
        page.Value=node.Id;
    }
    sealed class BackendPage(MainView owner,string id):Component
    {
        public string Id=>id;
        protected override Node Build()
        {
            _=owner.revision.Value;_ =owner.locale.Value;_ =owner.dark.Value;
            var body=Box(id=="home"?"content home-content":"content "+(id=="map"?"map-content":id=="settings"?"settings-content":id=="front"?"front-content":""),
                owner.PageContent(id));
            body.Id="Backend+"+id;
            return body;
        }
    }
}
