using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using F=AwA.FluentUI;


namespace NeoBPSys.AwAUI;

/// <summary>Read-only result of the actual validator, not a generated list of hypothetical findings.</summary>
public sealed record ValidationDetailsItem(string Severity,string Code,string ControlName,string PropertyName,string Message);
public sealed partial class MainView
{
    void OpenValidationDetails(IEnumerable<ValidationDetailsItem> messages)
    {
        var items=messages.ToArray();
        var window=new Window(new WindowOptions{
            Title=AppLocale.Text("验证详细信息"),Size=new Size(820,420),MinWidth=640,MinHeight=300,Resizable=true,
            Decorations=WindowDecorations.ExtendClientArea,StartupLocation=WindowStartupLocation.CenterScreen
        });
        classicWindows.Add(window);window.Closed+=_=>classicWindows.Remove(window);
        window.Content=new NativeValidationDetails(this,items);
        window.Show();
    }
    sealed class NativeValidationDetails(MainView owner,ValidationDetailsItem[] messages):Component
    {
        protected override string? GlobalStyleSheet=>owner.GlobalStyleSheet;
        protected override void OnMount(){if(Root?.Host is {} host)F.FluentControls.UseFluentUI(host);}
        static AotTableColumn<ValidationDetailsItem> Column(string header,int width,Func<ValidationDetailsItem,string> get)=>new(header,width,get);
        protected override Node Build()=>new F.Grid(
            F.Grid.At(new F.FluentTitleBar{Height=35,Title=AppLocale.Text("验证详细信息"),IconSource=ImageSource.FromFile(Path.Combine(AssetRoot,"icon.png")),IsPaneToggleVisible=false},0,0),
            F.Grid.At(new AotTypedTable<ValidationDetailsItem>{Rows=messages,Dark=owner.dark.Value,ViewHeight=315,
                RowKey=r=>r.Severity+"|"+r.Code+"|"+r.ControlName+"|"+r.PropertyName+"|"+r.Message,
                Columns=[Column("Severity",90,r=>r.Severity),Column("Code",130,r=>r.Code),
                         Column("ControlName",120,r=>r.ControlName),Column("PropertyName",120,r=>r.PropertyName),Column("Message",300,r=>r.Message)]},1,0),
            F.Grid.At(new F.StackPanel(new F.Button(AppLocale.Text("关闭"),_=>HostWindow?.Close()){Children=[new F.StackPanel(new F.SymbolIcon(F.Symbol.Cancel){Size=16},new Text(AppLocale.Text("关闭"))){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=8}]}){
                Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Style="justify-content:flex-end;margin:0 12px 12px 12px;"},2,0))
            {RowDefinitions="Auto,*,Auto",Class=owner.dark.Value?"app app-dark":"app",Style="width:100%;height:100%;"};
    }
}

