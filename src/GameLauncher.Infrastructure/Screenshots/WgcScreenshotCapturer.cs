using System.Runtime.InteropServices;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using WinRT;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// EXPERIMENTAL -- ainda não é o capturador usado em produção (ver
/// composition root em MainWindow.xaml.cs, que continua com
/// GdiScreenshotCapturer até isso ser validado de verdade em jogos reais).
///
/// GdiScreenshotCapturer (BitBlt via Graphics.CopyFromScreen) lê uma cópia
/// que o compositor de janelas (DWM) mantém da janela -- pra jogos com
/// apresentação em "flip model" (comum em engines modernas, incluindo o
/// LWJGL do Minecraft), essa cópia só é atualizada em transições de estado
/// da janela (foco, resize, carregamento), não a cada frame. Resultado
/// confirmado na prática: toda captura sai igual ao último desses
/// momentos, nunca o frame atual de verdade.
///
/// Windows.Graphics.Capture (a mesma API usada pelo Xbox Game Bar/
/// Ferramenta de Captura) lê o frame renderizado de verdade via uma
/// sessão de captura com Direct3D11, contornando esse problema de raiz --
/// só que MEIO contorna: capturar POR JANELA (GraphicsCaptureItem.CreateForWindow)
/// AINDA passa pelo mesmo redirecionamento do DWM que causa a staleness
/// do BitBlt, e na prática (confirmado com Minecraft de verdade) trazia o
/// mesmo sintoma -- print sempre igual ao último momento de transição de
/// estado da janela. Capturar POR MONITOR (CreateForMonitor) lê o buffer
/// final composto de verdade, sempre em dia, então a captura agora é do
/// monitor inteiro e recortada (via BitmapEncoder.BitmapTransform.Bounds)
/// só na área de tela ocupada pela janela do jogo.
/// </summary>
public class WgcScreenshotCapturer : IScreenshotCapturer
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    // GetWindowRect inclui uma borda invisível de redimensionamento que o
    // Windows adiciona à volta de janelas normais desde o Vista/Aero --
    // maior que a área realmente visível na tela. DWMWA_EXTENDED_FRAME_BOUNDS
    // devolve o retângulo "de verdade" (o que aparece na tela), que é o
    // que precisamos pra recortar certinho.
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out Rect pvAttribute, int cbAttribute);

    private const int DwmwaExtendedFrameBounds = 9;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect WorkArea;
        public uint Flags;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo info);

    public bool CaptureWindow(IntPtr windowHandle, string outputFilePath)
    {
        try
        {
            // IMPORTANTE: quem chama isso (atalho global de screenshot) faz
            // isso de forma síncrona na thread da UI (Dispatcher do WPF).
            // Sem o Task.Run aqui, "await"s dentro de CaptureWindowAsync
            // tentam retomar de volta nessa mesma thread da UI (captura o
            // SynchronizationContext do WPF por padrão) -- que está
            // bloqueada esperando exatamente esse resultado. Deadlock
            // confirmado na prática (app e até o jogo travavam de vez).
            // Task.Run tira a chamada inicial da thread da UI (sem
            // SynchronizationContext nenhum capturado), então os awaits
            // internos retomam livremente numa thread do pool.
            return Task.Run(() => CaptureWindowAsync(windowHandle, outputFilePath)).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            FileLogger.LogException($"[WgcScreenshotCapturer] CaptureWindow falhou (handle {windowHandle})", ex);
            return false;
        }
    }

    private static async Task<bool> CaptureWindowAsync(IntPtr windowHandle, string outputFilePath)
    {
        if (!GraphicsCaptureSession.IsSupported())
        {
            FileLogger.Log("[WgcScreenshotCapturer] GraphicsCaptureSession.IsSupported() = false (Windows antigo demais).");
            return false;
        }

        if (DwmGetWindowAttribute(windowHandle, DwmwaExtendedFrameBounds, out var windowRect, Marshal.SizeOf<Rect>()) != 0
            && !GetWindowRect(windowHandle, out windowRect))
        {
            FileLogger.Log($"[WgcScreenshotCapturer] Não consegui ler os limites da janela (handle {windowHandle}).");
            return false;
        }

        var monitorHandle = MonitorFromWindow(windowHandle, MonitorDefaultToNearest);
        var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitorHandle, ref monitorInfo))
        {
            FileLogger.Log($"[WgcScreenshotCapturer] GetMonitorInfo falhou pro handle {windowHandle}.");
            return false;
        }

        // Coordenadas da janela relativas ao monitor (a imagem capturada
        // representa só aquele monitor, começando em (0,0) -- não a área
        // de trabalho virtual inteira).
        var cropX = windowRect.Left - monitorInfo.Monitor.Left;
        var cropY = windowRect.Top - monitorInfo.Monitor.Top;
        var cropWidth = windowRect.Right - windowRect.Left;
        var cropHeight = windowRect.Bottom - windowRect.Top;
        var monitorWidth = monitorInfo.Monitor.Right - monitorInfo.Monitor.Left;
        var monitorHeight = monitorInfo.Monitor.Bottom - monitorInfo.Monitor.Top;

        // Clampa contra os limites do monitor -- uma janela parcialmente
        // fora da tela (ou um cálculo de borda arredondado) não pode gerar
        // um recorte que estoura o tamanho da imagem capturada.
        cropX = Math.Clamp(cropX, 0, Math.Max(0, monitorWidth - 1));
        cropY = Math.Clamp(cropY, 0, Math.Max(0, monitorHeight - 1));
        cropWidth = Math.Clamp(cropWidth, 1, monitorWidth - cropX);
        cropHeight = Math.Clamp(cropHeight, 1, monitorHeight - cropY);

        var item = CreateCaptureItemForMonitor(monitorHandle);

        using var d3dDevice = CreateDirect3DDevice();
        using var framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            d3dDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, numberOfBuffers: 2, item.Size);

        // Só precisamos de UM frame -- a sessão é fechada assim que ele chega
        // (ou depois de um timeout, pra não travar pra sempre se o jogo
        // estiver minimizado/oculto e nunca produzir frame nenhum).
        var frameTcs = new TaskCompletionSource<Direct3D11CaptureFrame?>();
        framePool.FrameArrived += (sender, _) =>
        {
            var frame = sender.TryGetNextFrame();
            frameTcs.TrySetResult(frame);
        };

        using var session = framePool.CreateCaptureSession(item);

        // O Windows desenha uma borda amarela ao redor do que está sendo
        // capturado via Windows.Graphics.Capture (indicador de privacidade,
        // Windows 11 22H2+) -- horrível de aparecer no meio de uma
        // gameplay pro screenshot automático. IsBorderRequired não existe
        // em Windows mais antigos; falha em silêncio nesse caso (a borda
        // aparece, mas a captura continua funcionando normalmente).
        try
        {
            session.IsBorderRequired = false;
        }
        catch (Exception ex)
        {
            FileLogger.Log($"[WgcScreenshotCapturer] Não consegui desligar a borda de captura (Windows antigo?): {ex.GetType().Name}: {ex.Message}");
        }

        session.StartCapture();

        var timeoutTask = Task.Delay(TimeSpan.FromSeconds(3));
        var completedTask = await Task.WhenAny(frameTcs.Task, timeoutTask).ConfigureAwait(false);

        if (completedTask == timeoutTask || frameTcs.Task.Result is not { } frame)
        {
            FileLogger.Log($"[WgcScreenshotCapturer] Nenhum frame recebido em 3s pro handle {windowHandle} (janela minimizada/oculta?).");
            return false;
        }

        using (frame)
        {
            // IAsyncOperation<T> (tipo WinRT) não tem ConfigureAwait como
            // Task<T> -- sem problema aqui, o Task.Run em CaptureWindow já
            // garante que não existe SynchronizationContext capturado pra
            // esses awaits tentarem (e travarem) retomar.
            using var softwareBitmap = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);

            Directory.CreateDirectory(Path.GetDirectoryName(outputFilePath)!);
            using var fileStream = new FileStream(outputFilePath, FileMode.Create, FileAccess.Write);
            using var randomAccessStream = fileStream.AsRandomAccessStream();

            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, randomAccessStream);
            encoder.SetSoftwareBitmap(softwareBitmap);
            // Recorta a captura do monitor inteiro só pra área de tela que
            // a janela do jogo ocupa -- ver cálculo de cropX/Y/Width/Height acima.
            encoder.BitmapTransform.Bounds = new BitmapBounds
            {
                X = (uint)cropX,
                Y = (uint)cropY,
                Width = (uint)cropWidth,
                Height = (uint)cropHeight,
            };
            await encoder.FlushAsync();
        }

        return true;
    }

    // --- Interop: criar um GraphicsCaptureItem a partir de um HWND ---
    // Não existe um método gerenciado direto pra isso -- só via essa
    // interface COM (IGraphicsCaptureItemInterop), que o próprio
    // GraphicsCaptureItem implementa por baixo dos panos.

    [ComImport]
    [Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsCaptureItemInterop
    {
        // Declarado explicitamente como retornando HRESULT + parâmetro de
        // saída (em vez de deixar o interop "converter" o último out em
        // valor de retorno, que é o padrão clássico do COM interop) --
        // esse padrão implícito se mostrou nao-confiável aqui na prática
        // (InvalidCastException ao chamar através do proxy gerado).
        [PreserveSig]
        int CreateForWindow([In] IntPtr window, [In] ref Guid iid, out IntPtr result);

        [PreserveSig]
        int CreateForMonitor([In] IntPtr monitor, [In] ref Guid iid, out IntPtr result);
    }

    // [MarshalAs(UnmanagedType.HString)] direto num parâmetro de DllImport
    // não é suportado pelo .NET moderno fora do modelo de projeção WinRT
    // (dá MarshalDirectiveException em runtime, mesmo compilando limpo) --
    // por isso o HSTRING é criado/destruído manualmente aqui.
    [DllImport("combase.dll", PreserveSig = false)]
    private static extern void RoGetActivationFactory(IntPtr activatableClassId, [In] ref Guid iid, out IntPtr factory);

    [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void WindowsCreateString(string sourceString, int length, out IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = false)]
    private static extern void WindowsDeleteString(IntPtr hstring);

    private static GraphicsCaptureItem CreateCaptureItemForMonitor(IntPtr hMonitor)
    {
        const string classId = "Windows.Graphics.Capture.GraphicsCaptureItem";
        WindowsCreateString(classId, classId.Length, out var classIdHandle);
        try
        {
            var interopIid = typeof(IGraphicsCaptureItemInterop).GUID;
            RoGetActivationFactory(classIdHandle, ref interopIid, out var factoryPointer);
            try
            {
                var interop = (IGraphicsCaptureItemInterop)Marshal.GetTypedObjectForIUnknown(factoryPointer, typeof(IGraphicsCaptureItemInterop));
                // typeof(GraphicsCaptureItem).GUID (a "assinatura" WinRT
                // gerada pelo CsWinRT) NÃO é o mesmo IID que CreateForMonitor
                // espera aqui -- precisa do IID de verdade da interface COM
                // padrão IGraphicsCaptureItem (fixo, documentado pela API).
                var itemGuid = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
                Marshal.ThrowExceptionForHR(interop.CreateForMonitor(hMonitor, ref itemGuid, out var itemPointer));
                try
                {
                    return MarshalInspectable<GraphicsCaptureItem>.FromAbi(itemPointer);
                }
                finally
                {
                    Marshal.Release(itemPointer);
                }
            }
            finally
            {
                Marshal.Release(factoryPointer);
            }
        }
        finally
        {
            WindowsDeleteString(classIdHandle);
        }
    }

    // --- Interop: criar um IDirect3DDevice (WinRT) a partir de um
    // ID3D11Device (Win32/COM cru) -- exigido pelo Direct3D11CaptureFramePool. ---

    [DllImport("d3d11.dll", EntryPoint = "CreateDirect3D11DeviceFromDXGIDevice", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    [DllImport("d3d11.dll", CharSet = CharSet.Unicode)]
    private static extern int D3D11CreateDevice(
        IntPtr adapter, int driverType, IntPtr software, int flags,
        IntPtr featureLevels, int featureLevelsCount, int sdkVersion,
        out IntPtr device, out int chosenFeatureLevel, out IntPtr immediateContext);

    private const int D3D_DRIVER_TYPE_HARDWARE = 1;
    private const int D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20;

    private static readonly Guid IdDxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");

    private static IDirect3DDevice CreateDirect3DDevice()
    {
        var hr = D3D11CreateDevice(
            adapter: IntPtr.Zero,
            driverType: D3D_DRIVER_TYPE_HARDWARE,
            software: IntPtr.Zero,
            flags: D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            featureLevels: IntPtr.Zero,
            featureLevelsCount: 0,
            sdkVersion: 7, // D3D11_SDK_VERSION
            out var d3dDevicePointer,
            out _,
            out var immediateContextPointer);
        Marshal.ThrowExceptionForHR(hr);
        Marshal.Release(immediateContextPointer);

        try
        {
            var dxgiDevicePointer = QueryInterface(d3dDevicePointer, IdDxgiDevice);
            try
            {
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgiDevicePointer, out var graphicsDevicePointer));
                try
                {
                    return MarshalInterface<IDirect3DDevice>.FromAbi(graphicsDevicePointer);
                }
                finally
                {
                    Marshal.Release(graphicsDevicePointer);
                }
            }
            finally
            {
                Marshal.Release(dxgiDevicePointer);
            }
        }
        finally
        {
            Marshal.Release(d3dDevicePointer);
        }
    }

    private static IntPtr QueryInterface(IntPtr comObject, Guid iid)
    {
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(comObject, in iid, out var result));
        return result;
    }
}
