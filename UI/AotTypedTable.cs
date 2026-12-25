using AwAUI;
using AwAUI.UI;
using F=AwA.FluentUI;
using System.Globalization;

namespace NeoBPSys.AwAUI;

/// <summary>Explicit typed columns, no dynamic member access. Implements the original readonly DataGrid interaction
/// with the same Fluent library when its TableView requires unsupported trimming fallback.</summary>
internal sealed record AotTableColumn<TRow>(string Header,double Width,Func<TRow,string> Text,Func<TRow,IComparable?>? SortValue=null);
internal sealed class AotTypedTable<TRow> : Component
{
    public required IReadOnlyList<TRow> Rows {get;set;}
    public required IReadOnlyList<AotTableColumn<TRow>> Columns {get;set;}
    public required Func<TRow,string> RowKey {get;set;}
    public Func<TRow,bool>? IsHighlighted {get;set;}
    public bool Dark {get;set;}
    public double ViewHeight {get;set;}=320;
    readonly State<int> sortColumn=new(-1);
    readonly State<bool> descending=new(false);
    readonly State<string> selectedKey=new("");
    internal int SortColumn=>sortColumn.Value;
    internal bool Descending=>descending.Value;
    internal string SelectedKey=>selectedKey.Value;
    internal void ToggleSort(int column)
    {
        if(column<0||column>=Columns.Count)return;
        if(sortColumn.Value==column)descending.Value=!descending.Value;
        else{sortColumn.Value=column;descending.Value=false;}
    }
    internal void SelectRow(TRow row)=>selectedKey.Value=RowKey(row);
    internal IReadOnlyList<TRow> OrderedRows()
    {
        int index=sortColumn.Value;if(index<0||index>=Columns.Count)return Rows;
        var column=Columns[index];
        IComparable? Key(TRow row)=>column.SortValue is {} getter?getter(row):column.Text(row);
        return (descending.Value?Rows.OrderByDescending(Key,KeyComparer.Instance):Rows.OrderBy(Key,KeyComparer.Instance)).ToArray();
    }
    sealed class KeyComparer:IComparer<IComparable?>
    {
        public static readonly KeyComparer Instance=new();
        public int Compare(IComparable? a,IComparable? b)
        {
            if(ReferenceEquals(a,b))return 0;if(a is null)return -1;if(b is null)return 1;
            if(a.GetType()==b.GetType())return a.CompareTo(b);
            return StringComparer.CurrentCulture.Compare(Convert.ToString(a,CultureInfo.CurrentCulture),Convert.ToString(b,CultureInfo.CurrentCulture));
        }
    }
    string Tracks=>string.Join(",",Columns.Select(c=>c.Width.ToString(CultureInfo.InvariantCulture)));
    double TotalWidth=>Columns.Sum(c=>c.Width);
    internal F.Button BuildHeaderButton(int i)
    {
        var c=Columns[i];
        return new F.Button{Children=[new F.StackPanel(new Text(c.Header){Style="font-size:14px;"},new Text(sortColumn.Value==i?(descending.Value?"▾":"▴"):""){Style="font-size:12px;"}){Orientation=global::AwAUI.Controls.Primitives.Orientation.Horizontal,Spacing=5,Style="align-items:center;"}],
            IsSubtle=true,AriaLabel=c.Header,OnClick=_=>ToggleSort(i),Style="height:40px;min-width:0;border:0;border-radius:0;justify-content:flex-start;padding:0 8px;"};
    }
    protected override Node Build()
    {
        string border="var(--aw-border)",header="var(--aw-surface)",selected="var(--aw-control-pressed)",current="var(--ControlFillColorSecondaryBrush,var(--aw-control-hover))";
        var headCells=Columns.Select((c,i)=>(Node)F.Grid.At(BuildHeaderButton(i),0,i)).ToArray();
        var head=new F.Grid(headCells){ColumnDefinitions=Tracks,Height=40,Width=TotalWidth,Background=header,Style="border-bottom:1px solid "+border+";"};
        Node BuildRow(TRow row)
        {
            bool active=SelectedKey==RowKey(row),highlight=IsHighlighted?.Invoke(row)==true;
            var cells=Columns.Select((col,i)=>(Node)F.Grid.At(new F.Border(new Text(col.Text(row)){Style="font-size:14px;white-space:nowrap;"+(highlight?"font-weight:600;":"")}){
                 Height=40,Padding=0,Style="padding:0 8px;justify-content:center;overflow:hidden;border-bottom:1px solid "+border+";"},0,i)).ToArray();
            var grid=new F.Grid(cells){ColumnDefinitions=Tracks,Width=TotalWidth,Height=40};
            return new F.Button{Key=RowKey(row),Children=[grid],IsSubtle=true,OnClick=_=>SelectRow(row),AriaLabel=string.Join(" ",Columns.Select(c=>c.Text(row))),
                Style=$"width:{TotalWidth.ToString(CultureInfo.InvariantCulture)}px;height:40px;padding:0;border:0;border-radius:0;background-color:{(active?selected:highlight?current:"transparent")};"};
        }
        var body=new F.ScrollViewer(new F.StackPanel(OrderedRows().Select(BuildRow).ToArray()){Width=TotalWidth}){
            HorizontalScrollBarVisibility=F.ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=F.ScrollBarVisibility.Auto,
            Style=FormattableString.Invariant($"height:{Math.Max(40,ViewHeight-40)}px;min-height:0;")
        };
        return new F.ScrollViewer(new F.StackPanel(head,body){Width=TotalWidth}){HorizontalScrollBarVisibility=F.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=F.ScrollBarVisibility.Disabled,Class="fl-table",Style=FormattableString.Invariant($"width:100%;min-height:{ViewHeight}px;")};
    }
}


