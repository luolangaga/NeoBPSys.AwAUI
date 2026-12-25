using System.Xml.Linq;
namespace NeoBPSys.AwAUI;
internal static class AppLocale
{
    static Dictionary<string,string> values=new(StringComparer.Ordinal);
    static Dictionary<string,string> byText=new(StringComparer.Ordinal);
    public static void Load(string directory,string language){
        var localized=new Dictionary<string,string>(StringComparer.Ordinal);
        var translatedText=new Dictionary<string,string>(StringComparer.Ordinal);
        if(!Directory.Exists(directory)){values=localized;byText=translatedText;return;}
        string suffix=language switch{"en-US"=>".en-us","ja-JP"=>".ja-jp",_=>""};
        foreach(var file in Directory.EnumerateFiles(directory,"*.resx").Where(f=>!Path.GetFileNameWithoutExtension(f).Contains('.'))){
          try{
            string category=Path.GetFileNameWithoutExtension(file);
            var zh=Read(file);
            var target=Path.Combine(directory,category+suffix+".resx");
            var translations=File.Exists(target)?Read(target):zh;
            foreach(var item in zh){string value=translations.TryGetValue(item.Key,out var translation)?translation:item.Value;
              localized[category+"."+item.Key]=value;localized.TryAdd(item.Key,value);
              if(!string.IsNullOrWhiteSpace(item.Value))translatedText.TryAdd(item.Value,value);
            }
          }catch(System.IO.IOException){}catch(System.Xml.XmlException){}
        }
        values=localized;byText=translatedText;
    }
    static Dictionary<string,string> Read(string path)=>XDocument.Load(path).Root?.Elements("data").Where(e=>e.Attribute("name") is not null&&e.Element("value") is not null).ToDictionary(e=>e.Attribute("name")!.Value,e=>e.Element("value")!.Value,StringComparer.Ordinal)??new();
    public static string Key(string name,string fallback)=>values.TryGetValue(name,out var value)?value:fallback;
    public static string Text(string? value)=>value is null?"":byText.TryGetValue(value,out var result)?result:value;
}


