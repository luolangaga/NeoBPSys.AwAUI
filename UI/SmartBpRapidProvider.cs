using AwAUI;
using AwAUI.UI;
using AwAUI.Platform;
using NeoBPSys.AwAUI.Ocr;
namespace NeoBPSys.AwAUI;
public sealed partial class MainView
{
    readonly State<bool> ocrUseRapid=new(false);
    readonly State<string> ocrRapidProfileId=new(RapidNativeModelCatalog.LatinId),ocrRapidModelFolder=new(""),ocrRapidStatus=new("包内 Latin 模型可用，中文/日文模型需原版签名匹配的本地文件。");
    sealed record OcrEngineChoice(bool Rapid,string Profile,string Folder);
    OcrEngineChoice CaptureOcrProviderChoice()=>new(ocrUseRapid.Value,ocrRapidProfileId.Value,ocrRapidModelFolder.Value);
    ILocalOcr CreateSelectedOcrEngine(string models,string lang,string library,OcrEngineChoice? choice=null,bool postGame=false)
    {
      if(choice is {Rapid:true} c&&(postGame||c.Profile=="ppocr-v5-zh-mobile")){
         var profile=RapidNativeModelCatalog.Read().First(p=>p.Id==c.Profile);
         return new NativeRapidOcr(profile,string.IsNullOrWhiteSpace(c.Folder)?null:c.Folder);
      }
      if(string.IsNullOrWhiteSpace(models))throw new InvalidOperationException("请先配置 Tesseract 模型目录及可信本地运行库。");
      return new NativeTesseractOcr(models,lang,string.IsNullOrWhiteSpace(library)?null:library);
    }
    void ChooseRapidProfile()
    {
      if(ocrBusy.Value||forceSyncBusy.Value)return;
      ShowModal(()=>Box("column",Tx("选择真实 CPU RapidOCR 模型","heading"),
          Box("column",RapidNativeModelCatalog.Read().Select(profile=>(Node)Btn(profile.Label,()=>{ocrRapidProfileId.Value=profile.Id;ocrRapidModelFolder.Value="";ocrRapidStatus.Value=profile.Bundled?"包内模型":"请选择原版模型目录并核对SHA256";CloseModal();})).ToArray()),Btn("取消",CloseModal)));
    }
    async Task PickRapidModelFolder()
    {
       if(ocrBusy.Value||forceSyncBusy.Value)return;
       try{var result=await Platform.Files.PickFolderAsync(new FilePickerOptions{Title="选择原版 RapidOCR 模型文件所在目录"});
         if(!result.IsOk||result.Value?.Path is not {} dir)return;
         var profile=RapidNativeModelCatalog.Read().First(p=>p.Id==ocrRapidProfileId.Value);
         await Task.Run(()=>RapidNativeModelCatalog.Verify(profile,dir));ocrRapidModelFolder.Value=dir;ocrRapidStatus.Value="四项模型 SHA256 均匹配。";}
       catch(Exception ex){ocrRapidStatus.Value=ex.Message;}
    }
    void ShowRapidManifest()
    {
       var profile=RapidNativeModelCatalog.Read().First(p=>p.Id==ocrRapidProfileId.Value);
       ShowModal(()=>Box("column",Tx("可信模型清单","heading"),Tx("仅接受下列原版清单中的完全匹配资产。不自动下载或安装运行库。","subtitle"),
          Box("column",profile.Files.Select(file=>(Node)Card(file.FileName,Tx(file.Sha256),Tx(file.Source??"本机可信 NuGet 包内资源","subtitle"))).ToArray()),TourTarget(Btn("关闭",CloseModal),"SmartBpRapidManifestClose")));
    }
    Node SmartBpRapidProviderControls()=>Box("column",
        Row(Btn(ocrUseRapid.Value?"赛后 OCR：RapidOCR":"OCR：Tesseract",()=>{if(!ocrBusy.Value&&!forceSyncBusy.Value)ocrUseRapid.Value=!ocrUseRapid.Value;}),
            Btn("选择 RapidOCR 模型",ChooseRapidProfile),Btn("选择并校验本地模型",()=>_ = PickRapidModelFolder()),TourTarget(Btn("查看模型清单",ShowRapidManifest),"SmartBpRapidManifestButton")),
        Tx(ocrRapidProfileId.Value+" · "+ocrRapidStatus.Value,"subtitle"),
        Tx("RapidOCR CPU 原生 AOT 辅助程序。包内 Latin 适用于英文/数字赛后；仅选中并通过原版 SHA256 校验的中文模型才用于 BP 阶段。其他情况保持 Tesseract。","subtitle"));
}
