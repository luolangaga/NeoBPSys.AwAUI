using System.Buffers.Binary;
using System.IO.Compression;
namespace NeoBPSys.AwAUI.Ocr;
public static class OcrFramePreview
{
    /// <summary>Grayscale PNG memory preview only; no external file/cache, no screenshot of other windows.</summary>
    public static byte[] Encode(OcrFrame frame,int maxWidth=600)
    {
      int w=Math.Min(frame.Width,Math.Clamp(maxWidth,1,1200));int h=Math.Max(1,(int)Math.Round((double)frame.Height*w/frame.Width));
      using var encoded=new MemoryStream();encoded.Write(new byte[]{137,80,78,71,13,10,26,10});
      byte[] header=new byte[13];BinaryPrimitives.WriteInt32BigEndian(header,w);BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),h);header[8]=8;header[9]=0;Chunk(encoded,"IHDR"u8,header);
      using var compressed=new MemoryStream();using(var z=new ZLibStream(compressed,CompressionLevel.Fastest,true)){
          var line=new byte[w+1];for(int y=0;y<h;y++){int sy=Math.Min(frame.Height-1,y*frame.Height/h);for(int x=0;x<w;x++)line[x+1]=frame.Gray[sy*frame.Width+Math.Min(frame.Width-1,x*frame.Width/w)];z.Write(line);}
      }
      Chunk(encoded,"IDAT"u8,compressed.ToArray());Chunk(encoded,"IEND"u8,[]);return encoded.ToArray();
    }
    static void Chunk(Stream stream,ReadOnlySpan<byte> name,ReadOnlySpan<byte> content)
    {
      Span<byte> size=stackalloc byte[4];BinaryPrimitives.WriteInt32BigEndian(size,content.Length);stream.Write(size);stream.Write(name);stream.Write(content);
      uint crc=0xffffffff;foreach(byte b in name)crc=Update(crc,b);foreach(byte b in content)crc=Update(crc,b);
      BinaryPrimitives.WriteUInt32BigEndian(size,~crc);stream.Write(size);
    }
    static uint Update(uint crc,byte b){crc^=b;for(int i=0;i<8;i++)crc=(crc&1)!=0?(crc>>1)^0xedb88320:crc>>1;return crc;}
}
