// GPL-derived tint formulas from upstream BackgroundImageTintProcessor.
using AwAUI.Imaging;
using AwAUI.UI;
using System.Globalization;
using System.IO.Compression;
using System.Buffers.Binary;
namespace NeoBPSys.AwAUI.Frontend;
internal static class FrontedTint
{
 public static ImageSource Create(string path,FrontedLayout layout,FrontedControl control,string color)
 {
  using var bmp=ImageDecoder.Decode(File.ReadAllBytes(path),16_777_216);
  var pixels=bmp.ToRgbaUnpremultiplied();var width=bmp.Width;var height=bmp.Height;
  var sx=width/layout.CanvasWidth;var sy=height/layout.CanvasHeight;
  var w=control.Width??0;var h=control.Height??0;
  if(w<=0||h<=0)throw new InvalidDataException("Empty tint region.");
  int outputWidth=Math.Clamp((int)Math.Ceiling(w*sx),1,4096),outputHeight=Math.Clamp((int)Math.Ceiling(h*sy),1,4096);
  if((long)outputWidth*outputHeight>8_388_608)throw new InvalidDataException("Tint region too large.");
  var r=control.Raw;int mode=(int)r.Num("TintMode",2);double strength=Math.Clamp(r.Num("TintStrength",1),0,1),texture=Math.Clamp(r.Num("TextureStrength",.45),0,1);
  if(color.Length!=9||!uint.TryParse(color.AsSpan(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var value))value=0xffffffff;
  byte red=(byte)(value>>16),green=(byte)(value>>8),blue=(byte)value;
  var points=r.Items("Points").Select(p=>(p.Num("X"),p.Num("Y"))).ToArray();
  bool inside(double px,double py){if(points.Length<3)return true;bool hit=false;for(int i=0,j=points.Length-1;i<points.Length;j=i++){var (x1,y1)=points[i];var(x2,y2)=points[j];if((y1>py)!=(y2>py)&&px<(x2-x1)*(py-y1)/(y2-y1)+x1)hit=!hit;}return hit;}
  int sample(int x,int y){var px=(int)Math.Floor((control.X+(x+.5)*w/outputWidth)*sx);var py=(int)Math.Floor((control.Y+(y+.5)*h/outputHeight)*sy);return px<0||px>=width||py<0||py>=height?-1:(py*width+px)*4;}
  double lum(int o)=>pixels[o]*.2126+pixels[o+1]*.7152+pixels[o+2]*.0722;
  double mean=0;long count=0;
  if(mode==2)for(var y=0;y<outputHeight;y++)for(var x=0;x<outputWidth;x++){if(!inside((x+.5)/outputWidth,(y+.5)/outputHeight))continue;int o=sample(x,y);if(o>=0&&pixels[o+3]>0){mean+=lum(o);count++;}}
  if(count>0)mean/=count;
  byte Clamp(double x)=>(byte)Math.Clamp(Math.Round(x),0,255);
  byte Mix(byte original,byte target)=>Clamp(original+(target-original)*strength);
  byte Target(byte original,byte tint,double l)=>mode==1?Clamp(original*tint/255d):mode==2?Clamp(tint+(l-mean)*texture):Clamp(Clamp(l)*tint/255d);
  var output=new byte[checked(outputWidth*outputHeight*4)];
  for(var y=0;y<outputHeight;y++)for(var x=0;x<outputWidth;x++){
   int i=sample(x,y);if(i<0||!inside((x+.5)/outputWidth,(y+.5)/outputHeight))continue;int j=(y*outputWidth+x)*4;var l=lum(i);
   output[j]=Mix(pixels[i],Target(pixels[i],red,l));output[j+1]=Mix(pixels[i+1],Target(pixels[i+1],green,l));output[j+2]=Mix(pixels[i+2],Target(pixels[i+2],blue,l));output[j+3]=pixels[i+3];
  }
  return ImageSource.FromBytes(Png(output,outputWidth,outputHeight),Guid.NewGuid().ToString("N"));
 }
 // Encode losslessly, retaining alpha; image owns compressed bytes, not borrowed bitmap pointers.
 static byte[] Png(byte[] rgba,int w,int h){
  using var dest=new MemoryStream();dest.Write(new byte[]{137,80,78,71,13,10,26,10});
  void Chunk(string type,byte[] bytes){
   Span<byte> word=stackalloc byte[4];BinaryPrimitives.WriteInt32BigEndian(word,bytes.Length);dest.Write(word);
   byte[] name=System.Text.Encoding.ASCII.GetBytes(type);dest.Write(name);dest.Write(bytes);
   uint crc=0xffffffff;foreach(var a in name.Concat(bytes)){crc^=a;for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}
   BinaryPrimitives.WriteUInt32BigEndian(word,~crc);dest.Write(word);
  }
  byte[] header=new byte[13];BinaryPrimitives.WriteInt32BigEndian(header,w);BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),h);header[8]=8;header[9]=6;Chunk("IHDR",header);
  using var bytes=new MemoryStream();using(var z=new ZLibStream(bytes,CompressionLevel.Fastest,true))for(int y=0;y<h;y++){z.WriteByte(0);z.Write(rgba,y*w*4,w*4);}
  Chunk("IDAT",bytes.ToArray());Chunk("IEND",[]);return dest.ToArray();
 }
}

