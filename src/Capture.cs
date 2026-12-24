using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Globalization;
using System.Windows;
using System.Windows.Interop;

namespace DeskGuide;

public static partial class Capture
{
    [StructLayout(LayoutKind.Sequential)]
    struct RectI { public int Left, Top, Right, Bottom; }
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool GetWindowRect(nint h, out RectI rect);
    [DllImport("user32")] static extern bool PrintWindow(nint h,nint dc,uint flags);
    [DllImport("user32")] static extern nint GetDC(nint h);
    [DllImport("user32")] static extern int ReleaseDC(nint h,nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern nint CreateCompatibleBitmap(nint dc,int w,int h);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [DllImport("user32")] static extern bool RegisterHotKey(nint h,int id,uint modifiers,uint key);
    [DllImport("user32")] public static extern bool UnregisterHotKey(nint h,int id);
    public const int Hotkey=2718;
    public static bool Subscribe(nint h) => RegisterHotKey(h, Hotkey,0x4006,0x78);

    public const int WatchKey=2719;
    public static bool SubscribeWatch(nint h)=>RegisterHotKey(h,WatchKey,0x4006,0x79);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h,out uint pid);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] static extern bool IsIconic(nint h);
    public static uint OwnerId(nint hwnd){
        return hwnd!=0 && GetWindowThreadProcessId(hwnd,out var pid)!=0?pid:0;
    }
    public static bool Active(nint hwnd,uint pid)=>pid!=0 && GetForegroundWindow()==hwnd &&
        OwnerId(hwnd)==pid && IsWindowVisible(hwnd) && !IsIconic(hwnd);

    // Only the selected window renders into this private DC. Never copy the desktop.
    static (byte[] pixels,int width,int height) Read(nint hwnd,Func<bool>? ready)
    {
        if(hwnd==0 || !GetWindowRect(hwnd,out var r)) throw new InvalidOperationException(Ui.T("Окно недоступно."));
        int w=r.Right-r.Left, h=r.Bottom-r.Top;
        if(w<50 || h<40 || w>OcrEngine.MaxImageDimension || h>OcrEngine.MaxImageDimension || (long)w*h>12000000)
            throw new InvalidOperationException(Ui.T("Измените размер окна или вставьте текст."));
        nint screen=GetDC(0), dc=CreateCompatibleDC(screen), bitmap=CreateCompatibleBitmap(screen,w,h);
        nint previous=SelectObject(dc,bitmap);
        try {
            if(ready!=null && !ready())throw new OperationCanceledException();
            if(screen==0 || dc==0 || bitmap==0 || previous==0 || !PrintWindow(hwnd,dc,2))
                throw new InvalidOperationException(Ui.T("Приложение не предоставило изображение."));
            SelectObject(dc,previous);
            var src=Imaging.CreateBitmapSourceFromHBitmap(bitmap,0,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            var image=new System.Windows.Media.Imaging.FormatConvertedBitmap(src,System.Windows.Media.PixelFormats.Bgr32,null,0);
            var pixels=new byte[w*h*4];
            image.CopyPixels(pixels,w*4,0);
            return (pixels,w,h);
        } finally {
            SelectObject(dc,previous);
            DeleteObject(bitmap);
            DeleteDC(dc);
            ReleaseDC(0,screen);
        }
    }
    static readonly SemaphoreSlim captureSlot=new(1,1);
    public static async Task<string> Extract(nint hwnd,CancellationToken token,Func<bool>? ready=null,Lang language=Lang.Auto,Func<byte[],bool>? unchanged=null)
    {
        if(!captureSlot.Wait(0))throw new InvalidOperationException(Ui.T("Предыдущее окно ещё занято."));
        var (pixels,width,height)=await Task.Run(()=>{
            try{token.ThrowIfCancellationRequested();return Read(hwnd,ready);}
            finally{captureSlot.Release();}
        }).WaitAsync(TimeSpan.FromSeconds(8),token);
        token.ThrowIfCancellationRequested();
        if(ready!=null && !ready())throw new OperationCanceledException();
        if(unchanged!=null && unchanged(System.Security.Cryptography.SHA256.HashData(pixels)))return "";
        return await Recognize(pixels,width,height,token,language);
    }

    public static Task<string> ExtractImage(System.Windows.Media.Imaging.BitmapSource source,CancellationToken token)
    {
        int w=source.PixelWidth,h=source.PixelHeight;
        if(w<1 || h<1 || w>OcrEngine.MaxImageDimension || h>OcrEngine.MaxImageDimension || (long)w*h>12000000)
            throw new InvalidOperationException(Ui.T("Скопируйте меньший фрагмент окна."));
        var image=new System.Windows.Media.Imaging.FormatConvertedBitmap(source,System.Windows.Media.PixelFormats.Bgr32,null,0);
        var bytes=new byte[w*h*4];
        image.CopyPixels(bytes,w*4,0);
        return Recognize(bytes,w,h,token);
    }

    static async Task<string> Recognize(byte[] pixels,int width,int height,CancellationToken token,Lang language=Lang.Auto)
    {
        using var bmp=SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(),BitmapPixelFormat.Bgra8,width,height,BitmapAlphaMode.Ignore);
        var languageTag=language is Lang.Bsl or Lang.Auto?"ru-RU":"en-US";
        var engine=OcrEngine.TryCreateFromLanguage(new Language(languageTag)) ?? OcrEngine.TryCreateFromUserProfileLanguages()
            ?? throw new InvalidOperationException(Ui.T("Не установлен язык распознавания Windows."));
        var response=await engine.RecognizeAsync(bmp).AsTask(token);
        string text=string.Join("\n",response.Lines.Select(l=>l.Text));
        if(string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException(Ui.T("Текст не найден. Вставьте его вручную."));
        return text;
    }
}
