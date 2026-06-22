using UnityEngine;
using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Text;
using System.Collections.Generic;

public class MJPEGStreamer : MonoBehaviour
{
    public enum CaptureSource
    {
        PassthroughCameraAccess,
        FinalView
    }

    [Tooltip("Optional. MJPEG captures the final headset/game view, not this camera's target texture.")]
    public Camera streamCamera;
    [Tooltip("QuestCameraKit-style source. Assign an MRUK/Meta.XR PassthroughCameraAccess component here, or leave empty to auto-find one.")]
    public MonoBehaviour passthroughCameraAccess;
    public CaptureSource captureSource = CaptureSource.PassthroughCameraAccess;
    public bool fallbackToFinalView = true;
    public int width = 1920;
    public int height = 1080;
    public int frameRate = 60;
    public int port = 8090;
    [Range(1, 100)] public int jpegQuality = 90;

    // --- Double-buffering ---
    // Two slots: encoder writes to the "back" buffer, clients read from the "front".
    // We only swap when a fully-encoded frame is ready, so clients always get the
    // newest complete frame and never block encoding.
    private byte[][] frameBuffers = new byte[2][];
    private int frontBufferIndex = 0;           // clients read from this slot
    private long frameVersion = 0;              // incremented every swap; clients track their last-seen version
    private readonly ReaderWriterLockSlim bufferLock = new ReaderWriterLockSlim();

    private TcpListener tcpListener;
    private Texture2D frameTexture;
    private RenderTexture scaledRT;             // persistent RT — no per-frame alloc
    private Coroutine captureCoroutine;

    // Stats
    private int activeClientCount = 0;
    private int totalClientsConnected = 0;
    private int totalClientsDisconnected = 0;
    private int framesCaptured = 0;
    private int framesSent = 0;
    private int framesSendFailed = 0;
    private int lastFrameBytes = 0;
    private float nextStatLogTime = 0f;
    private float nextCaptureWarningLogTime = 0f;
    private const float StatLogIntervalSec = 3f;
    private const float CaptureWarningLogIntervalSec = 2f;
    private bool isRunning = false;

    // Reusable screen-capture RT (avoids Texture2D alloc per frame for FinalView)
    private RenderTexture screenCaptureRT;

    void Start()
    {
        width     = Mathf.Max(16, width);
        height    = Mathf.Max(16, height);
        frameRate = Mathf.Max(1, frameRate);
        jpegQuality = Mathf.Clamp(jpegQuality, 1, 100);
        passthroughCameraAccess = ResolvePassthroughCameraAccess(passthroughCameraAccess);

        string localIP = GetLocalIPAddress();
        Debug.Log($"[MJPEG] Start — source={captureSource} res={width}x{height} fps={frameRate} quality={jpegQuality} port={port}");
        Debug.Log($"[MJPEG] Stream at: http://{localIP}:{port}/");

        // Persistent textures — created once, reused every frame
        frameTexture   = new Texture2D(width, height, TextureFormat.RGB24, false);
        scaledRT       = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        scaledRT.Create();

        // Persistent RT for screen captures so we don't allocate every frame
        screenCaptureRT = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
        screenCaptureRT.Create();

        try
        {
            tcpListener = new TcpListener(IPAddress.Any, port);
            tcpListener.Start();
            isRunning = true;
            Debug.Log($"[MJPEG] TcpListener started on 0.0.0.0:{port}");
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[MJPEG] TcpListener failed to start: {e.GetType().Name}: {e.Message}");
            return;
        }

        Thread listenerThread = new Thread(ListenForClients) { IsBackground = true };
        listenerThread.Start();

        captureCoroutine = StartCoroutine(CaptureFrames());
        Debug.Log($"[MJPEG] Frame capture started at {frameRate} fps");
    }

    void Update()
    {
        if (Time.unscaledTime >= nextStatLogTime)
        {
            nextStatLogTime = Time.unscaledTime + StatLogIntervalSec;
            Debug.Log($"[MJPEG] Stats — clients={activeClientCount} connected={totalClientsConnected} " +
                      $"disconnected={totalClientsDisconnected} captured={framesCaptured} " +
                      $"sent={framesSent} failed={framesSendFailed} frameSize={lastFrameBytes / 1024}KB");
        }
    }

    // ---------------------------------------------------------------------------
    // Frame capture — runs on the main thread after each rendered frame
    // ---------------------------------------------------------------------------

    private IEnumerator CaptureFrames()
    {
        var endOfFrame = new WaitForEndOfFrame();
        // Use a fixed interval coroutine timer to avoid drift.
        // We track the *intended* next capture time and skip ahead if we fall behind,
        // rather than doing Time.unscaledTime + interval each loop.
        double intervalSec   = 1.0 / frameRate;
        double nextCapture   = Time.unscaledTimeAsDouble;

        while (isRunning)
        {
            yield return endOfFrame;

            double now = Time.unscaledTimeAsDouble;

            // If we're behind (e.g. Unity stalled), snap forward so we don't
            // try to "catch up" by firing many frames in rapid succession.
            if (now >= nextCapture)
            {
                CaptureFrame();
                // Advance by one interval, but if we're really behind, align to now.
                nextCapture += intervalSec;
                if (nextCapture < now)
                    nextCapture = now + intervalSec;
            }

            // Yield null so we don't spin; next WaitForEndOfFrame re-evaluates the timer.
            yield return null;
        }
    }

    void CaptureFrame()
    {
        if (frameTexture == null || scaledRT == null) return;

        if (captureSource == CaptureSource.PassthroughCameraAccess)
        {
            if (TryCapturePassthroughCameraFrame()) return;
            if (!fallbackToFinalView) return;
        }

        CaptureFinalViewFrame();
    }

    private bool TryCapturePassthroughCameraFrame()
    {
        passthroughCameraAccess = ResolvePassthroughCameraAccess(passthroughCameraAccess);
        if (passthroughCameraAccess == null)
        {
            LogCaptureWarning("[MJPEG] PassthroughCameraAccess not found.");
            return false;
        }

        if (!IsPassthroughCameraPlaying(passthroughCameraAccess))
        {
            LogCaptureWarning($"[MJPEG] PassthroughCameraAccess not playing: {passthroughCameraAccess.name}");
            return false;
        }

        var sourceTexture = GetPassthroughCameraTexture(passthroughCameraAccess);
        if (sourceTexture == null)
        {
            LogCaptureWarning($"[MJPEG] GetTexture() returned null: {passthroughCameraAccess.name}");
            return false;
        }

        EncodeTextureToCurrentFrame(sourceTexture, $"pca={sourceTexture.width}x{sourceTexture.height}");
        return true;
    }

    private void CaptureFinalViewFrame()
    {
        // Blit the current back-buffer into our persistent RT instead of allocating
        // a new Texture2D via CaptureScreenshotAsTexture() every frame.
        // ScreenCapture.CaptureScreenshotIntoRenderTexture is the zero-alloc path.
        try
        {
            ScreenCapture.CaptureScreenshotIntoRenderTexture(screenCaptureRT);
            EncodeTextureToCurrentFrame(screenCaptureRT, $"screen={screenCaptureRT.width}x{screenCaptureRT.height}");
        }
        catch (System.Exception e)
        {
            LogCaptureWarning($"[MJPEG] CaptureFinalViewFrame failed: {e.GetType().Name}: {e.Message}");
        }
    }

    private void EncodeTextureToCurrentFrame(Texture sourceTexture, string sourceLabel)
    {
        var previousActiveRT = RenderTexture.active;
        try
        {
            // Blit into our persistent scaled RT
            Graphics.Blit(sourceTexture, scaledRT);

            RenderTexture.active = scaledRT;
            // ReadPixels with makeNoLongerReadable=false to keep the RT alive
            frameTexture.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            // Apply(updateMipmaps=false, makeNoLongerReadable=false) — skip mip rebuild
            frameTexture.Apply(false, false);

            byte[] jpegBytes = frameTexture.EncodeToJPG(jpegQuality);
            lastFrameBytes = jpegBytes.Length;

            // --- Double-buffer swap ---
            // Write into the back buffer (the slot that is NOT currently "front"),
            // then atomically promote it to front.
            int backIndex = 1 - frontBufferIndex;
            frameBuffers[backIndex] = jpegBytes;

            bufferLock.EnterWriteLock();
            try
            {
                frontBufferIndex = backIndex;
                Interlocked.Increment(ref frameVersion);
            }
            finally
            {
                bufferLock.ExitWriteLock();
            }

            framesCaptured++;

            if (framesCaptured % (frameRate * 5) == 0)
                Debug.Log($"[MJPEG] Captured frame={framesCaptured} source={sourceLabel} size={lastFrameBytes / 1024}KB");
        }
        catch (System.Exception e)
        {
            LogCaptureWarning($"[MJPEG] EncodeTextureToCurrentFrame failed: {e.GetType().Name}: {e.Message}");
        }
        finally
        {
            RenderTexture.active = previousActiveRT;
        }
    }

    private void LogCaptureWarning(string message)
    {
        if (Time.unscaledTime < nextCaptureWarningLogTime) return;
        nextCaptureWarningLogTime = Time.unscaledTime + CaptureWarningLogIntervalSec;
        Debug.LogWarning(message);
    }

    // ---------------------------------------------------------------------------
    // Network — listener + per-client threads
    // ---------------------------------------------------------------------------

    void ListenForClients()
    {
        Debug.Log("[MJPEG] ListenForClients thread running");
        while (isRunning)
        {
            try
            {
                TcpClient client = tcpListener.AcceptTcpClient();
                // Disable Nagle so small frame-header writes flush immediately
                client.NoDelay = true;
                string remoteIp = client.Client.RemoteEndPoint?.ToString() ?? "unknown";

                Interlocked.Increment(ref activeClientCount);
                totalClientsConnected++;
                Debug.Log($"[MJPEG] Client connected — ip={remoteIp} active={activeClientCount}");

                Thread t = new Thread(() => HandleClient(client, remoteIp))
                {
                    IsBackground = true,
                    Name = $"MJPEG-Client-{totalClientsConnected}"
                };
                t.Start();
            }
            catch (SocketException se)
            {
                if (!isRunning) break;
                Debug.LogWarning($"[MJPEG] ListenForClients SocketException: {se.Message}");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[MJPEG] ListenForClients error: {e.GetType().Name}: {e.Message}");
            }
        }
        Debug.Log("[MJPEG] ListenForClients thread exiting");
    }

    void HandleClient(TcpClient client, string remoteIp)
    {
        Debug.Log($"[MJPEG] HandleClient begin — client={remoteIp}");

        int framesWritten = 0;
        bool loggedWaiting = false;
        NetworkStream stream = null;

        // Per-client timing — we use Stopwatch for high-res intervals that don't drift.
        var sw = System.Diagnostics.Stopwatch.StartNew();
        long ticksPerFrame = System.Diagnostics.Stopwatch.Frequency / frameRate;
        long nextFrameTick = sw.ElapsedTicks;

        // Track which frame version this client last sent so we never re-send
        // the same frame twice in a row (avoids duplicate → sudden-jump stutter).
        long lastSentVersion = -1;

        try
        {
            stream = client.GetStream();

            // Read & discard HTTP request
            byte[] buf = new byte[4096];
            int n = stream.Read(buf, 0, buf.Length);
            string firstLine = Encoding.UTF8.GetString(buf, 0, n).Split('\n')[0];
            Debug.Log($"[MJPEG] HTTP from {remoteIp}: {firstLine.Trim()}");

            // HTTP response headers
            byte[] httpHeader = Encoding.UTF8.GetBytes(
                "HTTP/1.1 200 OK\r\n" +
                "Content-Type: multipart/x-mixed-replace; boundary=frame\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "Cache-Control: no-cache\r\n" +
                "Connection: keep-alive\r\n" +
                "\r\n");
            stream.Write(httpHeader, 0, httpHeader.Length);
            stream.Flush();

            // Reusable StringBuilder for frame headers (avoids per-frame string alloc)
            var sbHeader = new StringBuilder(128);

            while (isRunning && client.Connected)
            {
                // --- Rate limiting: block until next frame slot ---
                long now = sw.ElapsedTicks;
                if (now < nextFrameTick)
                {
                    // Sleep most of the wait, then spin the remainder for precision
                    long sleepTicks = nextFrameTick - now;
                    int sleepMs = (int)(sleepTicks * 1000 / System.Diagnostics.Stopwatch.Frequency) - 1;
                    if (sleepMs > 0) Thread.Sleep(sleepMs);
                    // Spin for sub-millisecond precision
                    while (sw.ElapsedTicks < nextFrameTick) { /* spin */ }
                }
                nextFrameTick += ticksPerFrame;
                // If we fell way behind, realign to avoid burst catch-up
                if (sw.ElapsedTicks > nextFrameTick + ticksPerFrame)
                    nextFrameTick = sw.ElapsedTicks + ticksPerFrame;

                // --- Fetch latest frame (read-lock for minimal contention) ---
                byte[] frame;
                long version;
                bufferLock.EnterReadLock();
                try
                {
                    version = Interlocked.Read(ref frameVersion);
                    frame   = frameBuffers[frontBufferIndex];
                }
                finally
                {
                    bufferLock.ExitReadLock();
                }

                if (frame == null)
                {
                    if (!loggedWaiting)
                    {
                        loggedWaiting = true;
                        Debug.LogWarning($"[MJPEG] Waiting for first frame — client={remoteIp}");
                    }
                    continue;
                }

                // Skip if this is the same frame we already sent
                if (version == lastSentVersion) continue;
                lastSentVersion = version;

                // --- Write MJPEG boundary + frame ---
                sbHeader.Clear();
                sbHeader.Append("--frame\r\nContent-Type: image/jpeg\r\nContent-Length: ");
                sbHeader.Append(frame.Length);
                sbHeader.Append("\r\n\r\n");

                byte[] headerBytes = Encoding.UTF8.GetBytes(sbHeader.ToString());
                byte[] footer      = Encoding.UTF8.GetBytes("\r\n");

                stream.Write(headerBytes, 0, headerBytes.Length);
                stream.Write(frame, 0, frame.Length);
                stream.Write(footer, 0, footer.Length);
                stream.Flush();

                framesWritten++;
                Interlocked.Increment(ref framesSent);

                if (framesWritten % (frameRate * 5) == 0)
                    Debug.Log($"[MJPEG] Streaming — client={remoteIp} frames={framesWritten} size={frame.Length / 1024}KB");
            }
        }
        catch (System.IO.IOException ioe)
        {
            Debug.Log($"[MJPEG] Client disconnected — client={remoteIp} frames={framesWritten} reason={ioe.Message}");
            Interlocked.Increment(ref framesSendFailed);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[MJPEG] HandleClient error — client={remoteIp} frames={framesWritten} {e.GetType().Name}: {e.Message}");
            Interlocked.Increment(ref framesSendFailed);
        }
        finally
        {
            Interlocked.Decrement(ref activeClientCount);
            totalClientsDisconnected++;
            Debug.Log($"[MJPEG] HandleClient end — client={remoteIp} frames={framesWritten} active={activeClientCount}");
            try { stream?.Close(); } catch { }
            try { client?.Close(); }  catch { }
        }
    }

    // ---------------------------------------------------------------------------
    // Reflection helpers — unchanged from original
    // ---------------------------------------------------------------------------

    private static MonoBehaviour ResolvePassthroughCameraAccess(MonoBehaviour configured)
    {
        if (IsPassthroughCameraAccess(configured)) return configured;
        foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (IsPassthroughCameraAccess(b)) return b;
        return null;
    }

    private static bool IsPassthroughCameraAccess(MonoBehaviour b)
    {
        if (b == null) return false;
        var t = b.GetType();
        return t.Name == "PassthroughCameraAccess" || t.FullName == "Meta.XR.PassthroughCameraAccess";
    }

    private static bool IsPassthroughCameraPlaying(MonoBehaviour ca)
    {
        var p = ca.GetType().GetProperty("IsPlaying");
        return p == null || p.PropertyType != typeof(bool) || (bool)p.GetValue(ca);
    }

    private static Texture GetPassthroughCameraTexture(MonoBehaviour ca)
    {
        var m = ca.GetType().GetMethod("GetTexture", System.Type.EmptyTypes);
        return m?.Invoke(ca, null) as Texture;
    }

    private string GetLocalIPAddress()
    {
        try
        {
            foreach (var ip in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
            {
                Debug.Log($"[MJPEG] Found IP: {ip} (family={ip.AddressFamily})");
                if (ip.AddressFamily == AddressFamily.InterNetwork)
                    return ip.ToString();
            }
        }
        catch (System.Exception e) { Debug.LogWarning($"[MJPEG] GetLocalIPAddress: {e.Message}"); }
        return "unknown";
    }

    // ---------------------------------------------------------------------------
    // Cleanup
    // ---------------------------------------------------------------------------

    void OnDestroy()
    {
        Debug.Log($"[MJPEG] OnDestroy — captured={framesCaptured} sent={framesSent} failed={framesSendFailed}");
        isRunning = false;

        if (captureCoroutine != null) { StopCoroutine(captureCoroutine); captureCoroutine = null; }

        try { tcpListener?.Stop(); } catch (System.Exception e) { Debug.LogWarning($"[MJPEG] Stop error: {e.Message}"); }

        if (frameTexture    != null) { Destroy(frameTexture);    frameTexture    = null; }
        if (scaledRT        != null) { scaledRT.Release();       scaledRT        = null; }
        if (screenCaptureRT != null) { screenCaptureRT.Release(); screenCaptureRT = null; }

        bufferLock.Dispose();
        Debug.Log("[MJPEG] Cleanup complete");
    }
}