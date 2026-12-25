using System.Buffers.Binary;
using System.IO.Compression;

namespace NeoBPSys.AwAUI.Ocr;

/// <summary>Immutable-by-convention grayscale OCR frame. The storage is owned by this instance.</summary>
public sealed class OcrFrame
{
    public const int MaxPixels = 24_000_000;
    public int Width { get; }
    public int Height { get; }
    public byte[] Gray { get; }
    public OcrFrame(int width,int height,byte[] gray)
    {
      ValidateSize(width,height);
      if(gray.Length!=checked(width*height))throw new ArgumentException("Invalid gray frame length",nameof(gray));
      Width=width;Height=height;Gray=gray;
    }
    internal static void ValidateSize(int w,int h)
    {if(w<=0||h<=0||w>10000||h>10000||(long)w*h>MaxPixels)throw new InvalidDataException("Image dimensions exceed OCR limits.");}
    public static OcrFrame FromRgba(int width,int height,ReadOnlySpan<byte> rgba,int stride)
    {
      ValidateSize(width,height);
      if(stride<checked(width*4)||(long)stride*height>rgba.Length)throw new ArgumentException("Invalid RGBA buffer");
      var gray=new byte[checked(width*height)];
      for(int y=0;y<height;y++)for(int x=0;x<width;x++)
      {
        int i=y*stride+x*4;
        gray[y*width+x]=Luminance(rgba[i],rgba[i+1],rgba[i+2],rgba[i+3]);
      }
      return new(width,height,gray);
    }
    static byte Luminance(int r,int g,int b,int alpha=255)
    {
      int v=(77*r+150*g+29*b+128)>>8;
      return (byte)((v*alpha+255*(255-alpha)+127)/255);
    }
    public OcrFrame Crop(Rect r)
    {
      if(r.X<0||r.Y<0||r.Width<=0||r.Height<=0||r.Right>Width||r.Bottom>Height)throw new ArgumentOutOfRangeException(nameof(r));
      var data=new byte[checked(r.Width*r.Height)];
      for(var y=0;y<r.Height;y++)Gray.AsSpan((r.Y+y)*Width+r.X,r.Width).CopyTo(data.AsSpan(y*r.Width,r.Width));
      return new(r.Width,r.Height,data);
    }
    public OcrFrame ScaleNearest(int factor)
    {
      if(factor<1||factor>4)throw new ArgumentOutOfRangeException(nameof(factor));
      ValidateSize(checked(Width*factor),checked(Height*factor));
      int w=Width*factor,h=Height*factor; var bytes=new byte[w*h];
      for(int y=0;y<h;y++)for(int x=0;x<w;x++)bytes[y*w+x]=Gray[(y/factor)*Width+x/factor];
      return new(w,h,bytes);
    }
    public OcrFrame Invert(){var b=new byte[Gray.Length];for(int i=0;i<b.Length;i++)b[i]=(byte)(255-Gray[i]);return new(Width,Height,b);}
    public OcrFrame Threshold(byte threshold=128)
    {var b=new byte[Gray.Length];for(int i=0;i<b.Length;i++)b[i]=Gray[i]>=threshold?(byte)255:(byte)0;return new(Width,Height,b);}
    public static async Task<OcrFrame> LoadExplicitFileAsync(string path,CancellationToken token=default)
    {
      if(string.IsNullOrWhiteSpace(path))throw new ArgumentException("Choose an image first.");
      var f=new FileInfo(path);
      if(!f.Exists||f.Length>64*1024*1024)throw new IOException("Image absent or exceeds 64 MiB.");
      var b=await File.ReadAllBytesAsync(f.FullName,token).ConfigureAwait(false);
      return Decode(b);
    }
    public static OcrFrame Decode(ReadOnlySpan<byte> b)
    {
      if(b.Length>=8 && b[..8].SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))return DecodePng(b);
      if(b.Length>=54 && b[0]=='B'&&b[1]=='M')return DecodeBmp(b);
      throw new InvalidDataException("Choose a non-interlaced 8-bit PNG or an uncompressed 24/32-bit BMP.");
    }
    static OcrFrame DecodeBmp(ReadOnlySpan<byte> b)
    {
      int offset=BinaryPrimitives.ReadInt32LittleEndian(b[10..]);int w=BinaryPrimitives.ReadInt32LittleEndian(b[18..]);
      int signedHeight=BinaryPrimitives.ReadInt32LittleEndian(b[22..]);if(signedHeight==int.MinValue)throw new InvalidDataException();
      int h=Math.Abs(signedHeight);ValidateSize(w,h);
      int bits=BinaryPrimitives.ReadUInt16LittleEndian(b[28..]);int compression=BinaryPrimitives.ReadInt32LittleEndian(b[30..]);
      if(bits is not (24 or 32)||compression!=0||offset<54)throw new InvalidDataException("Unsupported BMP layout.");
      int stride=checked(((w*bits+31)/32)*4);
      if((long)offset+(long)stride*h>b.Length)throw new InvalidDataException("Truncated BMP.");
      var gray=new byte[w*h];
      for(int y=0;y<h;y++)for(int x=0;x<w;x++)
      {
        int i=offset+(signedHeight>0?h-y-1:y)*stride+x*(bits/8);gray[y*w+x]=Luminance(b[i+2],b[i+1],b[i]);
      }
      return new(w,h,gray);
    }
    static OcrFrame DecodePng(ReadOnlySpan<byte> b)
    {
      int w=0,h=0,channels=0,color=0; byte[]? palette=null,alpha=null;using var ids=new MemoryStream();
      int pos=8;bool ihdr=false;bool end=false;
      while(pos+12<=b.Length)
      {
        int len=BinaryPrimitives.ReadInt32BigEndian(b[pos..]);if(len<0 || (long)pos+12+len>b.Length)throw new InvalidDataException("Truncated PNG chunk.");
        var type=b.Slice(pos+4,4);var chunk=b.Slice(pos+8,len);pos+=len+12;
        if(type.SequenceEqual("IHDR"u8))
        {
          if(ihdr||len!=13)throw new InvalidDataException("Invalid IHDR.");
          w=BinaryPrimitives.ReadInt32BigEndian(chunk);h=BinaryPrimitives.ReadInt32BigEndian(chunk[4..]);ValidateSize(w,h);
          int depth=chunk[8];color=chunk[9];channels=color switch{0=>1,2=>3,3=>1,4=>2,6=>4,_=>0};
          if(depth!=8||channels==0||chunk[10]!=0||chunk[11]!=0||chunk[12]!=0)throw new InvalidDataException("Only 8-bit non-interlaced PNG supported.");
          ihdr=true;
        }
        else if(type.SequenceEqual("IDAT"u8)){if(!ihdr)throw new InvalidDataException();ids.Write(chunk);}
        else if(type.SequenceEqual("PLTE"u8))palette=chunk.ToArray();
        else if(type.SequenceEqual("tRNS"u8))alpha=chunk.ToArray();
        else if(type.SequenceEqual("IEND"u8)){end=true;break;}
      }
      if(!ihdr||!end||ids.Length==0)throw new InvalidDataException("Incomplete PNG.");
      if(color==3&&(palette==null||palette.Length%3!=0||palette.Length>768))throw new InvalidDataException("Invalid PNG palette.");
      int rowBytes=checked(w*channels);var filtered=new byte[checked((rowBytes+1)*h)];
      ids.Position=0;using(var z=new ZLibStream(ids,CompressionMode.Decompress,true)){z.ReadExactly(filtered);if(z.ReadByte()!=-1)throw new InvalidDataException("Unexpected PNG decompressed length.");}
      var prev=new byte[rowBytes];var row=new byte[rowBytes];var gray=new byte[w*h];
      for(int y=0;y<h;y++)
      {
        int start=y*(rowBytes+1);byte filter=filtered[start];if(filter>4)throw new InvalidDataException("Invalid PNG filter.");
        for(int x=0;x<rowBytes;x++)
        {
          int a=x>=channels?row[x-channels]:0;int up=prev[x];int c=x>=channels?prev[x-channels]:0;
          int predictor=filter switch{0=>0,1=>a,2=>up,3=>(a+up)/2,4=>Paeth(a,up,c),_=>0};
          row[x]=unchecked((byte)(filtered[start+1+x]+predictor));
        }
        for(int x=0;x<w;x++)
        {
          int i=x*channels;byte value=color switch
          {0=>row[i],2=>Luminance(row[i],row[i+1],row[i+2]),3=>PaletteLum(row[i],palette!,alpha),4=>Luminance(row[i],row[i],row[i],row[i+1]),6=>Luminance(row[i],row[i+1],row[i+2],row[i+3]),_=>throw new InvalidDataException()};
          gray[y*w+x]=value;
        }
        (row,prev)=(prev,row);
      }
      return new(w,h,gray);
    }
    static byte PaletteLum(int index,byte[] p,byte[]? a)
    {if(index*3+2>=p.Length)throw new InvalidDataException("Palette index");return Luminance(p[index*3],p[index*3+1],p[index*3+2],a!=null&&index<a.Length?a[index]:255);}
    static int Paeth(int a,int b,int c){int p=a+b-c,pa=Math.Abs(p-a),pb=Math.Abs(p-b),pc=Math.Abs(p-c);return pa<=pb&&pa<=pc?a:pb<=pc?b:c;}
}
