using RapidOcrNet;
using SkiaSharp;
using System.Diagnostics;
if(args.Length==5&&args[0]=="--serve")return Serve(args);
if(args.Length!=2)return 2;
string model=args[0],source=args[1];
string det=Path.Combine(model,"ch_PP-OCRv5_mobile_det.onnx"),cls=Path.Combine(model,"ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx"),rec=Path.Combine(model,"latin_PP-OCRv5_rec_mobile_infer.onnx"),dict=Path.Combine(model,"ppocrv5_latin_dict.txt");
foreach(var f in new[]{det,cls,rec,dict})if(!File.Exists(f))throw new FileNotFoundException("Pinned package model missing",f);
using var ocr=new RapidOcr();var watch=Stopwatch.StartNew();ocr.InitModels(det,cls,rec,dict,1);Console.WriteLine($"RapidOcrNet native init ms={watch.ElapsedMilliseconds}");
using var image=SKBitmap.Decode(source);if(image is null)return 2;
watch.Restart();var result=ocr.Detect(image,RapidOcrOptions.Default);Console.WriteLine($"RapidOcrNet native detect ms={watch.ElapsedMilliseconds}");
var text=result.TextBlocks.Select(block=>block.Text).ToArray();foreach(string t in text)Console.WriteLine("REAL RAPID "+t);
bool passed=text.Any(t=>t.Contains("Player0",StringComparison.OrdinalIgnoreCase))&&text.Any(t=>t.Contains("11",StringComparison.Ordinal));
Console.WriteLine(passed?"PASS native real generated Latin table":"FAIL native generated Latin table");return passed?0:1;

static int Serve(string[] args)
{
   using var input=new BinaryReader(Console.OpenStandardInput());
   using var output=new BinaryWriter(Console.OpenStandardOutput());
   void Text(string text){var b=System.Text.Encoding.UTF8.GetBytes(text);output.Write(b.Length);output.Write(b);}
   try{
      using var ocr=new RapidOcr();
      ocr.InitModels(args[1],args[2],args[3],args[4],1);
      output.Write(0x52415044);output.Flush();
      while(true){
         int width;try{width=input.ReadInt32();}catch(EndOfStreamException){return 0;}
         int height=input.ReadInt32();if(width==0&&height==0)return 0;
         if(width<=0||height<=0||(long)width*height>24_000_000)throw new InvalidDataException("Invalid frame size");
         int n=checked(width*height);byte[] gray=input.ReadBytes(n);if(gray.Length!=n)throw new EndOfStreamException();
         using var bitmap=new SKBitmap(new SKImageInfo(width,height,SKColorType.Gray8,SKAlphaType.Opaque));
         for(int y=0;y<height;y++)System.Runtime.InteropServices.Marshal.Copy(gray,y*width,bitmap.GetPixels()+y*bitmap.RowBytes,width);
         var result=ocr.Detect(bitmap,RapidOcrOptions.Default);
         var blocks=result.TextBlocks.Where(b=>!string.IsNullOrWhiteSpace(b.Text)&&b.BoxPoints.Length>0).Take(4096).ToArray();
         output.Write(blocks.Length);
         foreach(var block in blocks){
             Text(block.Text.Trim());double confidence=block.CharScores is {Length:>0}?block.CharScores.Average(v=>(double)v):block.BoxScore;
             output.Write(Math.Clamp(confidence,0,1));int x=Math.Clamp(block.BoxPoints.Min(p=>p.X),0,width-1),y=Math.Clamp(block.BoxPoints.Min(p=>p.Y),0,height-1);
             int right=Math.Clamp(block.BoxPoints.Max(p=>p.X),x+1,width),bottom=Math.Clamp(block.BoxPoints.Max(p=>p.Y),y+1,height);
             output.Write(x);output.Write(y);output.Write(right-x);output.Write(bottom-y);
         }
         output.Flush();
      }
   }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
}