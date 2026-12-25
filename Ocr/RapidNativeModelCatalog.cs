using System.Security.Cryptography;
using System.Text.Json;
namespace NeoBPSys.AwAUI.Ocr;
public sealed record RapidModelAsset(string FileName,string Sha256,string? Source);
public sealed record RapidModelProfile(string Id,string Label,bool Bundled,IReadOnlyList<RapidModelAsset> Files);
public static class RapidNativeModelCatalog
{
  public const string LatinId="bundled-v5-latin";
  public static IReadOnlyList<RapidModelProfile> Read()
  {
    var profiles=new List<RapidModelProfile>{new(LatinId,"PP-OCRv5 Latin（包内英文/数字）",true,[
       new("ch_PP-OCRv5_mobile_det.onnx","4d97c44a20d30a81aad087d6a396b08f786c4635742afc391f6621f5c6ae78ae",null),
       new("ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx","54379ae5174d026780215fc748a7f31910dee36818e63d49e17dc598ecc82df7",null),
       new("latin_PP-OCRv5_rec_mobile_infer.onnx","b20bd37c168a570f583afbc8cd7925603890efbcdc000a59e22c269d160b5f5a",null),
       new("ppocrv5_latin_dict.txt","7629ffd77277fd4093b556769752ee9f7c881754a8544c79a7c438cd9a93d1e6",null)])};
    using var source=typeof(RapidNativeModelCatalog).Assembly.GetManifestResourceStream("NeoBPSys.Ocr.Assets.RapidOcrModelManifest.json")!;
    using var json=JsonDocument.Parse(source);
    foreach(var profile in json.RootElement.GetProperty("models").EnumerateArray()){
      var files=new List<RapidModelAsset>();foreach(var k in new[]{"det","cls","rec","dict"}){
        var e=profile.GetProperty(k);files.Add(new(e.GetProperty("fileName").GetString()!,e.GetProperty("sha256").GetString()!,e.GetProperty("downloadUrl").GetString()));}
      profiles.Add(new(profile.GetProperty("id").GetString()!,profile.GetProperty("displayName").GetString()!,false,files));
    }
    return profiles;
  }
  public static string[] Verify(RapidModelProfile profile,string? selectedFolder)
  {
    string folder=profile.Bundled?Path.Combine(AppContext.BaseDirectory,"OcrRuntime","rapid","models","v5"):selectedFolder??throw new InvalidOperationException("Select model folder explicitly.");
    return profile.Files.Select(file=>{
      if(Path.GetFileName(file.FileName)!=file.FileName)throw new InvalidDataException("Invalid model file name");
      string path=Path.Combine(folder,file.FileName);if(!File.Exists(path))throw new FileNotFoundException("Missing pinned model "+file.FileName,path);
      using var stream=File.OpenRead(path);if(!Convert.ToHexString(SHA256.HashData(stream)).Equals(file.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Model SHA256 mismatch: "+file.FileName);
      return path;
    }).ToArray();
  }
}
