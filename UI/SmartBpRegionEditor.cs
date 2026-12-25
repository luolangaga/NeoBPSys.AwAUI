using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Ocr;
using neo_bpsys_wpf.Core;
using System.Globalization;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    SmartBpRecognitionLayoutProfile liveOcrLayoutProfile=LoadPreferredOcrProfile();
    SmartBpRecognitionLayoutProfile? isolatedTourOcrProfile;
    SmartBpRecognitionLayoutProfile ocrLayoutProfile{get=>OriginalTourActive?isolatedTourOcrProfile!:liveOcrLayoutProfile;set{if(OriginalTourActive)isolatedTourOcrProfile=value;else liveOcrLayoutProfile=value;}}
    static string OcrProfileDefaultPath=>Path.Combine(AppConstants.AppDataPath,"SmartBP","DefaultRegionProfile.json");
    static SmartBpRecognitionLayoutProfile LoadPreferredOcrProfile()
    {try{if(File.Exists(OcrProfileDefaultPath))return SmartBpRegionProfileCodec.ReadFile(OcrProfileDefaultPath);}catch{}return SmartBpNativeService.ReadDefaultLayout();}
    void SetPreferredOcrProfile()
    {
        if(OriginalTourActive){Report("教程不会读取真实截图或修改真实OCR设置");return;}
        if(ocrBusy.Value)return;
        string path=OcrProfileDefaultPath,tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{Directory.CreateDirectory(Path.GetDirectoryName(path)!);SmartBpRegionProfileCodec.SaveNew(tmp,ocrLayoutProfile);
          File.Move(tmp,path,true);regionEditorStatus.Value="已保存为应用下次启动使用的默认区域。";}
        catch(Exception e){regionEditorStatus.Value=e.Message;}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    readonly State<bool> showOcrRegions=new(false);
    readonly State<SmartBpRecognitionRegion> editedOcrRegion=new(SmartBpRecognitionRegion.PhaseTop);
    readonly State<string> regionPreviewPath=new(""),regionEditorStatus=new("原版16:9布局");
    readonly OcrTextDraft regionX=new(""),regionY=new(""),regionWidth=new(""),regionHeight=new("");
    int previewW=1660,previewH=934;
    readonly State<int> regionLayoutRevision=new(0);
    Element? regionDragged;long regionPointerId;double regionDragStartX,regionDragStartY,regionDragDx,regionDragDy;
    SmartBpRecognitionRegionRect? regionDragOriginal;
    SmartBpRecognitionRegion regionDragId;
    bool regionResizing;
    void SelectOcrRegion(SmartBpRecognitionRegion id)
    {
      editedOcrRegion.Value=id;var r=ocrLayoutProfile.Regions[SmartBpRegionProfileCodec.Id(id)];
      string Percent(double v)=>(v*100).ToString("0.###",CultureInfo.InvariantCulture);
      regionX.Value=Percent(r.X);regionY.Value=Percent(r.Y);regionWidth.Value=Percent(r.Width);regionHeight.Value=Percent(r.Height);regionLayoutRevision.Value++;
    }
    void UpdateOcrRegion(SmartBpRecognitionRegion id,double x,double y,double w,double h)
    {
       if(ocrBusy.Value){Report("请先停止正在运行的OCR。");return;}
       try{var key=SmartBpRegionProfileCodec.Id(id);ocrLayoutProfile.Regions[key]=SmartBpRegionProfileCodec.Edit(ocrLayoutProfile.Regions[key],x,y,w,h);
         ocrLayoutProfile.Id="user-custom";ocrLayoutProfile.BaseAspectRatio=$"{previewW}:{previewH}";SelectOcrRegion(id);regionEditorStatus.Value="已编辑，应用于下一次识别。";Refresh();}
       catch(Exception ex){regionEditorStatus.Value=ex.Message;}
    }
    void ApplyOcrRegionNumbers()
    {
       try{double Read(string t)=>double.Parse(t,CultureInfo.InvariantCulture)/100;UpdateOcrRegion(editedOcrRegion.Value,Read(regionX.Value),Read(regionY.Value),Read(regionWidth.Value),Read(regionHeight.Value));}
       catch(Exception ex){regionEditorStatus.Value="请输入有效百分比："+ex.Message;}
    }
    async Task PickOcrRegionPreview()
    {
        if(OriginalTourActive){Report("教程不会读取真实截图或修改真实OCR设置");return;}
       if(ocrBusy.Value)return;
       try{var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="选择本地/合成 BP 预览图（PNG/BMP）",AllowMultiple=false});
          if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} file)return;
          var frame=await OcrFrame.LoadExplicitFileAsync(file);previewW=frame.Width;previewH=frame.Height;regionPreviewPath.Value=file;regionEditorStatus.Value="已加载您明确选择的本地图像。";}
       catch(Exception ex){regionEditorStatus.Value=ex.Message;}
    }
    async Task LoadOcrRegionProfile()
    {
        if(OriginalTourActive){Report("教程不会读取真实截图或修改真实OCR设置");return;}
       if(ocrBusy.Value)return;
       try{var result=await Platform.Files.PickFilesAsync(new FilePickerOptions{Title="导入原版兼容的七区域 OCR 配置 JSON",AllowMultiple=false});
          if(!result.IsOk||result.Value?.FirstOrDefault()?.Path is not {} file)return;
          var loaded=SmartBpRegionProfileCodec.ReadFile(file);ocrLayoutProfile=loaded;SelectOcrRegion(editedOcrRegion.Value);regionEditorStatus.Value="已加载："+loaded.Id;Refresh();}
       catch(Exception ex){regionEditorStatus.Value=ex.Message;}
    }
    async Task SaveOcrRegionProfile()
    {
       if(OriginalTourActive&&originalTourScratch is {} scratch){SmartBpRegionProfileCodec.SaveNew(Path.Combine(scratch,"OcrLayout-"+Guid.NewGuid().ToString("N")+".json"),ocrLayoutProfile);regionEditorStatus.Value="已保存隔离教程区域，真实设置未变更";return;}
       if(ocrBusy.Value)return;
       try{var result=await Platform.Files.PickFolderAsync(new FilePickerOptions{Title="选择新配置的保存目录"});
          if(!result.IsOk||result.Value?.Path is not {} dir)return;
          string file=Path.Combine(dir,"BpRecognitionLayoutProfile-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json");
          SmartBpRegionProfileCodec.SaveNew(file,ocrLayoutProfile);regionEditorStatus.Value="已另存为："+file;}
       catch(Exception ex){regionEditorStatus.Value=ex.Message;}
    }
    Node RegionOverlay(SmartBpRecognitionRegion id,double viewW,double viewH,bool resize=false)
    {
       var r=ocrLayoutProfile.Regions[SmartBpRegionProfileCodec.Id(id)];bool selected=editedOcrRegion.Value==id;
       double x=r.X*viewW,y=r.Y*viewH,w=r.Width*viewW,h=r.Height*viewH;if(resize){x+=w-9;y+=h-9;w=h=9;}
       return new Div{Key=(resize?"resize-":"region-")+id,
          Style=FormattableString.Invariant($"position:absolute;z-index:{(resize?110:100)};left:{x}px;top:{y}px;width:{w}px;height:{h}px;border:{(selected?"2px solid #1597ff":"1px solid #f5d663")};background:{(resize?"#1597ff":"#3397ff20")};cursor:{(resize?"nwse-resize":"move")};"),
          Children=resize?[]:[Tx(BpRegionLabel(id),"subtitle")],
          OnPointerDown=e=>{if(ocrBusy.Value||e.CurrentTarget is not {} el)return;regionDragged=el;regionPointerId=e.PointerId;regionDragStartX=e.Position.X;regionDragStartY=e.Position.Y;regionDragDx=regionDragDy=0;var current=ocrLayoutProfile.Regions[SmartBpRegionProfileCodec.Id(id)];regionDragOriginal=new(){X=current.X,Y=current.Y,Width=current.Width,Height=current.Height};regionDragId=id;regionResizing=resize;
              try{el.SetPointerCapture(e.PointerId);}catch{regionDragged=null;regionDragOriginal=null;}e.PreventDefault();e.StopPropagation();},
          OnPointerMove=e=>{if(regionDragged is null||regionPointerId!=e.PointerId)return;regionDragDx=e.Position.X-regionDragStartX;regionDragDy=e.Position.Y-regionDragStartY;
             regionDragged.SetStyleOverride("transform",FormattableString.Invariant($"translate({regionDragDx}px,{regionDragDy}px)"));Root?.Host?.RequestFrame();e.PreventDefault();},
          OnPointerUp=e=>{if(regionDragged is not {} el||regionPointerId!=e.PointerId||regionDragOriginal is not {} original)return;
             regionDragged=null;regionDragOriginal=null;if(el.HasPointerCapture(e.PointerId))el.ReleasePointerCapture(e.PointerId);el.SetStyleOverride("transform","none");
             if(Math.Abs(regionDragDx)+Math.Abs(regionDragDy)>1)
                if(regionResizing)UpdateOcrRegion(regionDragId,original.X,original.Y,original.Width+regionDragDx/viewW,original.Height+regionDragDy/viewH);
                else UpdateOcrRegion(regionDragId,original.X+regionDragDx/viewW,original.Y+regionDragDy/viewH,original.Width,original.Height);
             else SelectOcrRegion(regionDragId);e.PreventDefault();e.StopPropagation();},
          OnPointerCancel=e=>{if(regionDragged is not {} el||regionPointerId!=e.PointerId)return;regionDragged=null;regionDragOriginal=null;el.SetStyleOverride("transform","none");if(el.HasPointerCapture(e.PointerId))el.ReleasePointerCapture(e.PointerId);}
       };
    }
    async Task TestOcrContactSheet()
    {
        if(OriginalTourActive){Report("教程不会读取真实截图或修改真实OCR设置");return;}
        if(ocrBusy.Value||string.IsNullOrWhiteSpace(regionPreviewPath.Value))return;
        string path=regionPreviewPath.Value,models=ocrModelFolder.Value,lang=ocrLanguages.Value,lib=ocrLibraryPath.Value;var providerChoice=CaptureOcrProviderChoice();
        var layout=SmartBpRegionProfileCodec.Clone(ocrLayoutProfile);var cancellation=new CancellationTokenSource();bpCancellation=cancellation;ocrBusy.Value=true;
        try{
          var result=await Task.Run(async()=>{
            var frame=await OcrFrame.LoadExplicitFileAsync(path);
            var sheet=SmartBpOcrContactSheetBuilder.Build(frame,layout,Enum.GetValues<SmartBpRecognitionRegion>());
            using var engine=CreateSelectedOcrEngine(models,lang,lib,providerChoice);var ocr=await engine.RecognizeAsync(sheet.Frame,cancellationToken:cancellation.Token);
            var mapped=SmartBpOcrContactSheetMapper.MapLinesToRegions(ocr,sheet.Regions,out int unmapped);
            return (Preview:OcrFramePreview.Encode(sheet.Frame),Mapped:mapped,Unmapped:unmapped);
          },cancellation.Token);
          Root?.Host?.Dispatcher?.Post(()=>{if(!ReferenceEquals(bpCancellation,cancellation)||cancellation.IsCancellationRequested||page.Peek()!="smartbp"||!showOcrRegions.Peek())return;var image=ImageSource.FromBytes(result.Preview);ShowModal(()=>Box("column",Tx("原版拼接板真实OCR测试","heading"),
              new Image{Source=image,Style="width:440px;height:300px;object-fit:contain;"},Tx($"未映射行数：{result.Unmapped}"),
              Box("column",result.Mapped.Select(k=>(Node)Card(BpRegionLabel(k.Key),Tx(k.Value.FullText))).ToArray()),Btn("关闭",CloseModal)));});
        }catch(OperationCanceledException){}
        catch(Exception e){Root?.Host?.Dispatcher?.Post(()=>{if(ReferenceEquals(bpCancellation,cancellation))regionEditorStatus.Value=e.Message;});}
        finally{Root?.Host?.Dispatcher?.Post(()=>{if(ReferenceEquals(bpCancellation,cancellation)){bpCancellation=null;ocrBusy.Value=false;}cancellation.Dispose();});}
    }
    // Retained for old internal fixture field bindings; production uses the real independent window.
    Node LegacySmartBpRegionEditorCard()
    {
       if(!showOcrRegions.Value)return Card("识别区域配置",TourTarget(Btn("自定义七个识别区域",()=>{showOcrRegions.Value=true;SelectOcrRegion(editedOcrRegion.Value);}),"SmartBpExpandRegions"));
       _=regionLayoutRevision.Value;
       double aspect=OriginalTourActive?1660d/934:(double)previewW/Math.Max(1,previewH),viewW=Math.Min(600,360*aspect),viewH=viewW/aspect;
       var overlay=new List<Node>{(OriginalTourActive||regionPreviewPath.Value.Length==0)?Styled("column",FormattableString.Invariant($"width:{viewW}px;height:{viewH}px;background:#26303b;color:white;"),Tx("请选择本地比赛截图以预览区域。")):
           new Image{Source=ImageSource.FromFile(regionPreviewPath.Value),Style=FormattableString.Invariant($"position:absolute;left:0;top:0;width:{viewW}px;height:{viewH}px;object-fit:fill;")}};
       overlay.AddRange(Enum.GetValues<SmartBpRecognitionRegion>().Select(k=>RegionOverlay(k,viewW,viewH)));
       overlay.Add(RegionOverlay(editedOcrRegion.Value,viewW,viewH,true));
       return Card("识别区域配置",
          Tx(ocrBusy.Value?"识别运行中，停止后才能修改。":"拖动边界或右下角把手，或直接输入百分比。仅使用明确选择的本地图像。","subtitle"),
          Row(Btn("选择预览图",()=>_ = PickOcrRegionPreview()),Btn("导入配置",()=>_ = LoadOcrRegionProfile()),TourTarget(Btn("另存配置",()=>_ = SaveOcrRegionProfile()),"SmartBpSaveRegionButton"),Btn("拼接板OCR测试",()=>_ = TestOcrContactSheet()),Btn("设为启动默认",()=>Confirm("保存启动默认区域","替换本应用此前保存的区域配置；不会修改原版或其他文件。",SetPreferredOcrProfile)),Btn("还原原版",()=>{if(ocrBusy.Value)return;ocrLayoutProfile=SmartBpNativeService.ReadDefaultLayout();SelectOcrRegion(editedOcrRegion.Value);Refresh();}),TourTarget(Btn("收起",()=>{showOcrRegions.Value=false;if(regionDragged is {} el){if(el.HasPointerCapture(regionPointerId))el.ReleasePointerCapture(regionPointerId);el.SetStyleOverride("transform","none");regionDragged=null;regionDragOriginal=null;}}),"SmartBpCollapseRegions")),
          TourTarget(Box("wrap",Enum.GetValues<SmartBpRecognitionRegion>().Select(id=>(Node)TourTarget(Btn(BpRegionLabel(id),()=>SelectOcrRegion(id),id==editedOcrRegion.Value?"btn btn-primary":"btn"),"SmartBpRegionSelect-"+id)).ToArray()),"SmartBpRegionListPanel"),
          TourTarget(Styled("column",FormattableString.Invariant($"position:relative;width:{viewW}px;height:{viewH}px;overflow:hidden;"),overlay.ToArray()),"SmartBpRegionPreviewPanel"),
          Row(Tx("X %"),TourTarget(Field(regionX.Value,s=>regionX.Value=s,"width:66px;"),"SmartBpInputRegionX"),Tx("Y %"),TourTarget(Field(regionY.Value,s=>regionY.Value=s,"width:66px;"),"SmartBpInputRegionY"),
              Tx("宽 %"),TourTarget(Field(regionWidth.Value,s=>regionWidth.Value=s,"width:66px;"),"SmartBpInputRegionWidth"),Tx("高 %"),TourTarget(Field(regionHeight.Value,s=>regionHeight.Value=s,"width:66px;"),"SmartBpInputRegionHeight"),TourTarget(Btn("应用",ApplyOcrRegionNumbers),"SmartBpApplyRegionNumbers")),
          TourTarget(Tx(regionEditorStatus.Value,"subtitle"),"SmartBpRegionStatus"));
    }
}
