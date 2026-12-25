using System.Runtime.InteropServices;
using System.Text;

namespace NeoBPSys.AwAUI.Ocr;

/// <summary>Local OCR contract. Returns real geometric evidence, never synthesized results.</summary>
public interface ILocalOcr : IDisposable
{
    string Provider { get; }
    Task<OcrTextBlockResult> RecognizeAsync(OcrFrame frame,int pageSegMode=11,bool words=false,CancellationToken cancellationToken=default);
}

/// <summary>NativeAOT-compatible Tesseract C API. No P/Invoke through generated/reflection SDK or subprocess.</summary>
public sealed unsafe class NativeTesseractOcr : ILocalOcr
{
    private readonly object _sync=new();
    private nint _library,_api,_leptonica;
    private readonly delegate* unmanaged[Cdecl]<nint> _create;
    private readonly delegate* unmanaged[Cdecl]<nint,void> _delete;
    private readonly delegate* unmanaged[Cdecl]<nint,byte*,byte*,int> _init;
    private readonly delegate* unmanaged[Cdecl]<nint,int,void> _setPsm;
    private readonly delegate* unmanaged[Cdecl]<nint,byte*,int,int,int,int,void> _setImage;
    private readonly delegate* unmanaged[Cdecl]<nint,nint,int> _recognize;
    private readonly delegate* unmanaged[Cdecl]<nint,nint> _getIterator;
    private readonly delegate* unmanaged[Cdecl]<nint,int,nint> _getText;
    private readonly delegate* unmanaged[Cdecl]<nint,int,float> _confidence;
    private readonly delegate* unmanaged[Cdecl]<nint,nint> _pageIterator;
    private readonly delegate* unmanaged[Cdecl]<nint,int,int*,int*,int*,int*,int> _box;
    private readonly delegate* unmanaged[Cdecl]<nint,int,int> _next;
    private readonly delegate* unmanaged[Cdecl]<nint,void> _deleteText,_deleteIterator,_clear;
    public string Provider {get;}
    /// <summary>Windows callers must supply an absolute trusted local library file path. Linux defaults to the installed system library.</summary>
    public NativeTesseractOcr(string tessdataDirectory,string languages="chi_sim+eng",string? trustedNativeLibrary=null)
    {
      string model=Path.GetFullPath(tessdataDirectory);
      var langs=languages.Split('+',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
      if(langs.Length==0||langs.Any(l=>l.Length>40||l.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='_'&&c!='-')))throw new ArgumentException("Invalid language IDs.");
      foreach(var lang in langs) if(!File.Exists(Path.Combine(model,lang+".traineddata")))throw new FileNotFoundException($"Missing Tesseract language data: {lang}",Path.Combine(model,lang+".traineddata"));
      if(OperatingSystem.IsWindows()&&(string.IsNullOrWhiteSpace(trustedNativeLibrary)||!Path.IsPathFullyQualified(trustedNativeLibrary)))
        throw new InvalidOperationException("Select the installed trusted Tesseract native runtime (absolute DLL path). No arbitrary DLL discovery.");
      string lib=trustedNativeLibrary is not null?Path.GetFullPath(trustedNativeLibrary):OperatingSystem.IsLinux()?"libtesseract.so.5":
         throw new PlatformNotSupportedException("Provide the trusted native Tesseract library for this platform.");
      try
      {
        // Companion library shipped with upstream NuGet x64 package, loaded from the same explicit trusted path.
        if(OperatingSystem.IsWindows()&&string.Equals(Path.GetFileName(lib),"tesseract50.dll",StringComparison.OrdinalIgnoreCase))
        {
          var dependency=Path.Combine(Path.GetDirectoryName(lib)!,"leptonica-1.82.0.dll");
          if(File.Exists(dependency))_leptonica=NativeLibrary.Load(dependency);
        }
        _library=NativeLibrary.Load(lib);
        nint Export(string name)=>NativeLibrary.GetExport(_library,name);
        _create=(delegate* unmanaged[Cdecl]<nint>)Export("TessBaseAPICreate");
        _delete=(delegate* unmanaged[Cdecl]<nint,void>)Export("TessBaseAPIDelete");
        _init=(delegate* unmanaged[Cdecl]<nint,byte*,byte*,int>)Export("TessBaseAPIInit3");
        _setPsm=(delegate* unmanaged[Cdecl]<nint,int,void>)Export("TessBaseAPISetPageSegMode");
        _setImage=(delegate* unmanaged[Cdecl]<nint,byte*,int,int,int,int,void>)Export("TessBaseAPISetImage");
        _recognize=(delegate* unmanaged[Cdecl]<nint,nint,int>)Export("TessBaseAPIRecognize");
        _getIterator=(delegate* unmanaged[Cdecl]<nint,nint>)Export("TessBaseAPIGetIterator");
        _getText=(delegate* unmanaged[Cdecl]<nint,int,nint>)Export("TessResultIteratorGetUTF8Text");
        _confidence=(delegate* unmanaged[Cdecl]<nint,int,float>)Export("TessResultIteratorConfidence");
        _pageIterator=(delegate* unmanaged[Cdecl]<nint,nint>)Export("TessResultIteratorGetPageIteratorConst");
        _box=(delegate* unmanaged[Cdecl]<nint,int,int*,int*,int*,int*,int>)Export("TessPageIteratorBoundingBox");
        _next=(delegate* unmanaged[Cdecl]<nint,int,int>)Export("TessResultIteratorNext");
        _deleteText=(delegate* unmanaged[Cdecl]<nint,void>)Export("TessDeleteText");
        _deleteIterator=(delegate* unmanaged[Cdecl]<nint,void>)Export("TessResultIteratorDelete");
        _clear=(delegate* unmanaged[Cdecl]<nint,void>)Export("TessBaseAPIClear");
        var ver=(delegate* unmanaged[Cdecl]<nint>)Export("TessVersion");
        Provider="Tesseract C API "+Marshal.PtrToStringUTF8(ver());
        _api=_create();
        if(_api==0)throw new InvalidOperationException("Tesseract failed to create API.");
        byte[] dir=Encoding.UTF8.GetBytes(model+Path.DirectorySeparatorChar+'\0');
        byte[] langBytes=Encoding.UTF8.GetBytes(string.Join('+',langs)+'\0');
        fixed(byte* pd=dir,pl=langBytes) if(_init(_api,pd,pl)!=0)throw new InvalidOperationException("Tesseract initialization failed.");
      }
      catch
      {
        if(_api!=0&&_delete!=null){_delete(_api);_api=0;}
        if(_library!=0){NativeLibrary.Free(_library);_library=0;}if(_leptonica!=0){NativeLibrary.Free(_leptonica);_leptonica=0;}throw;
      }
    }
    public Task<OcrTextBlockResult> RecognizeAsync(OcrFrame frame,int pageSegMode=11,bool words=false,CancellationToken cancellationToken=default)
    {
      ArgumentNullException.ThrowIfNull(frame);
      if(pageSegMode<0||pageSegMode>13)throw new ArgumentOutOfRangeException(nameof(pageSegMode));
      return Task.Run(()=>Recognize(frame,pageSegMode,words,cancellationToken),cancellationToken);
    }
    private OcrTextBlockResult Recognize(OcrFrame frame,int psm,bool words,CancellationToken token)
    {
      lock(_sync)
      {
        token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_api==0,this);
        var lines=new List<OcrTextLine>();
        int level=words?3:2; // RIL_WORD or RIL_TEXTLINE, exact native enum values.
        fixed(byte* px=frame.Gray)
        {
          try
          {
            _setPsm(_api,psm);_setImage(_api,px,frame.Width,frame.Height,1,frame.Width);
            if(_recognize(_api,0)!=0)throw new InvalidOperationException("Native Tesseract recognition failed.");
            token.ThrowIfCancellationRequested();
            var iterator=_getIterator(_api);
            if(iterator!=0)
            {
              try
              {
                do
                {
                  token.ThrowIfCancellationRequested();
                  nint ptr=_getText(iterator,level);
                  if(ptr==0)continue;
                  string content;
                  try{content=(Marshal.PtrToStringUTF8(ptr)??string.Empty).Trim();}finally{_deleteText(ptr);}
                  if(string.IsNullOrWhiteSpace(content))continue;
                  int x1,y1,x2,y2;
                  if(_box(_pageIterator(iterator),level,&x1,&y1,&x2,&y2)==0||x2<=x1||y2<=y1)continue;
                  double confidence=Math.Clamp((double)_confidence(iterator,level)/100,0,1);
                  if(!double.IsFinite(confidence))confidence=0;
                  lines.Add(new(content,confidence,new(x1,y1,x2-x1,y2-y1),(x1+x2)*.5,(y1+y2)*.5,Provider));
                }while(_next(iterator,level)!=0);
              }finally{_deleteIterator(iterator);}
            }
          }finally{_clear(_api);}
        }
        lines.Sort((a,b)=>a.CenterY.CompareTo(b.CenterY) is var order&&order!=0?order:a.CenterX.CompareTo(b.CenterX));
        return new(lines,string.Join('\n',lines.Select(x=>x.Text)),Provider);
      }
    }
    public void Dispose()
    {
      lock(_sync)
      {
        if(_api!=0){_delete(_api);_api=0;}
        if(_library!=0){NativeLibrary.Free(_library);_library=0;}
        if(_leptonica!=0){NativeLibrary.Free(_leptonica);_leptonica=0;}
      }
      GC.SuppressFinalize(this);
    }
}
