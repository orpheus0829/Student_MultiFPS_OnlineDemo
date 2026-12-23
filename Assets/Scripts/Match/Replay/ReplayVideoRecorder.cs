using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

public sealed class ReplayVideoRecorder : MonoBehaviour
{
    private const int FrameRate = 24;
    private readonly ConcurrentQueue<byte[]> _audio = new ConcurrentQueue<byte[]>();
    private readonly List<ReplayAudioCapture> _audioCaptures = new List<ReplayAudioCapture>();
    private ReplayAviWriter _writer;
    private RenderTexture _screen;
    private RenderTexture _scaled;
    private Texture2D _frame;
    private Coroutine _capture;
    private byte[] _lastFrame;
    private byte[] _pendingAudio;
    private int _pendingAudioOffset;
    private int _sampleRate;
    private double _startedAt;
    private float _openingWhiteFadeDuration;
    private readonly byte[] _whiteBlend = new byte[256];
    private volatile bool _recording;
    private string _outputPath;
    private string _temporaryPath;

    public bool IsRecording { get { return _recording; } }
    public string OutputPath { get { return _outputPath; } }

    public void Begin(string outputPath, float openingWhiteFadeDuration = 0f)
    {
        if (_recording) throw new InvalidOperationException("回放视频正在录制。");
        if (string.IsNullOrWhiteSpace(outputPath))
            throw new ArgumentException("视频保存路径不能为空。", nameof(outputPath));
        _outputPath = Path.GetFullPath(outputPath);
        _temporaryPath = _outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(_outputPath));
        float scale = Mathf.Min(1f, 1280f / Mathf.Max(1, Screen.width),
            720f / Mathf.Max(1, Screen.height));
        int width = Mathf.Max(2, Mathf.FloorToInt(Screen.width * scale) / 2 * 2);
        int height = Mathf.Max(2, Mathf.FloorToInt(Screen.height * scale) / 2 * 2);
        _sampleRate = Mathf.Max(8000, AudioSettings.outputSampleRate);
        _openingWhiteFadeDuration = Mathf.Max(0f, openingWhiteFadeDuration);
        try
        {
            _writer = new ReplayAviWriter(_temporaryPath, width, height, FrameRate, _sampleRate);
            _scaled = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            _scaled.Create();
            _frame = new Texture2D(width, height, TextureFormat.RGB24, false);
            AudioListener[] listeners = FindObjectsByType<AudioListener>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < listeners.Length; i++)
            {
                ReplayAudioCapture capture = listeners[i].gameObject.AddComponent<ReplayAudioCapture>();
                capture.Initialize(ReceiveAudio);
                _audioCaptures.Add(capture);
            }
            _startedAt = Time.realtimeSinceStartupAsDouble;
            _recording = true;
            _capture = StartCoroutine(CaptureFrames());
        }
        catch
        {
            Cancel();
            throw;
        }
    }

    public void Finish()
    {
        if (!_recording && _writer == null) return;
        _recording = false;
        try
        {
            if (_writer != null)
            {
                CaptureFrame();
                int frames = Mathf.Max(_writer.FrameCount + 1, Mathf.CeilToInt(
                    (float)(Time.realtimeSinceStartupAsDouble - _startedAt) * FrameRate));
                if (_lastFrame != null)
                    while (_writer.FrameCount < frames) _writer.WriteFrame(_lastFrame);
                if (_writer.FrameCount == 0) throw new InvalidOperationException("尚未录到视频画面。");
                FlushAudio(true);
                _writer.Dispose();
                _writer = null;
                File.Move(_temporaryPath, _outputPath);
                ReplayVideoExportSettings.PublishDownloadedVideo(_outputPath);
                Debug.Log("回放视频已保存：" + _outputPath, this);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("回放视频保存失败：" + exception.Message, this);
            Cancel();
        }
        finally
        {
            ReleaseCapture();
        }
    }

    public void Cancel()
    {
        _recording = false;
        try { _writer?.Dispose(); }
        catch (Exception exception) { Debug.LogWarning("视频写入中断：" + exception.Message, this); }
        _writer = null;
        ReleaseCapture();
        try
        {
            if (!string.IsNullOrWhiteSpace(_temporaryPath) && File.Exists(_temporaryPath))
                File.Delete(_temporaryPath);
        }
        catch (Exception exception) { Debug.LogWarning("临时视频清理失败：" + exception.Message, this); }
    }

    private IEnumerator CaptureFrames()
    {
        WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
        double nextFrameAt = _startedAt;
        while (_recording)
        {
            yield return endOfFrame;
            if (!_recording) yield break;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextFrameAt) continue;
            try
            {
                CaptureFrame();
                int frames = Mathf.Max(1, Mathf.FloorToInt(
                    (float)(now - _startedAt) * FrameRate) + 1);
                while (_writer.FrameCount < frames) _writer.WriteFrame(_lastFrame);
                FlushAudio(false);
                nextFrameAt = _startedAt + (double)_writer.FrameCount / FrameRate;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("回放视频录制中断：" + exception.Message, this);
                _capture = null;
                Cancel();
                yield break;
            }
        }
    }

    private void CaptureFrame()
    {
        if (!_screen || _screen.width != Screen.width || _screen.height != Screen.height)
        {
            if (_screen) { _screen.Release(); Destroy(_screen); }
            _screen = new RenderTexture(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height),
                0, RenderTextureFormat.ARGB32);
            _screen.Create();
        }
        ScreenCapture.CaptureScreenshotIntoRenderTexture(_screen);
        Graphics.Blit(_screen, _scaled, new Vector2(1f, -1f), new Vector2(0f, 1f));
        RenderTexture previous = RenderTexture.active;
        try
        {
            RenderTexture.active = _scaled;
            _frame.ReadPixels(new Rect(0, 0, _frame.width, _frame.height), 0, 0, false);
            ApplyOpeningWhiteFlash();
            _lastFrame = _frame.EncodeToJPG(80);
        }
        finally
        {
            RenderTexture.active = previous;
        }
    }

    private void ApplyOpeningWhiteFlash()
    {
        if (_openingWhiteFadeDuration <= 0f) return;
        float progress = _writer.FrameCount == 0 ? 0f :
            (float)(Time.realtimeSinceStartupAsDouble - _startedAt) / _openingWhiteFadeDuration;
        if (progress >= 1f) return;
        progress = Mathf.Clamp01(progress);
        for (int i = 0; i < _whiteBlend.Length; i++)
            _whiteBlend[i] = (byte)Mathf.RoundToInt(Mathf.Lerp(255f, i, progress));
        var pixels = _frame.GetRawTextureData<byte>();
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = _whiteBlend[pixels[i]];
    }

    private void ReceiveAudio(float[] data, int channels)
    {
        if (!_recording || channels <= 0) return;
        int frames = data.Length / channels;
        byte[] pcm = new byte[frames * 4];
        for (int i = 0; i < frames; i++)
        {
            for (int channel = 0; channel < 2; channel++)
            {
                float sample = data[i * channels + Math.Min(channel, channels - 1)];
                short value = (short)Math.Round(Math.Max(-1d, Math.Min(1d, sample)) * short.MaxValue);
                int offset = i * 4 + channel * 2;
                pcm[offset] = (byte)value;
                pcm[offset + 1] = (byte)(value >> 8);
            }
        }
        _audio.Enqueue(pcm);
    }

    private void FlushAudio(bool finish)
    {
        if (_writer == null) return;
        long target = (long)_writer.FrameCount * _sampleRate / FrameRate * 4;
        while (_writer.AudioBytes < target)
        {
            if (_pendingAudio == null)
            {
                if (!_audio.TryDequeue(out _pendingAudio)) break;
                _pendingAudioOffset = 0;
            }
            int count = (int)Math.Min(target - _writer.AudioBytes,
                _pendingAudio.Length - _pendingAudioOffset);
            _writer.WriteAudio(_pendingAudio, _pendingAudioOffset, count);
            _pendingAudioOffset += count;
            if (_pendingAudioOffset == _pendingAudio.Length) _pendingAudio = null;
        }
        if (!finish) return;
        byte[] silence = new byte[8192];
        while (_writer.AudioBytes < target)
            _writer.WriteAudio(silence, 0, (int)Math.Min(silence.Length, target - _writer.AudioBytes));
    }

    private void ReleaseCapture()
    {
        _recording = false;
        if (_capture != null) StopCoroutine(_capture);
        _capture = null;
        for (int i = 0; i < _audioCaptures.Count; i++)
        {
            if (!_audioCaptures[i]) continue;
            _audioCaptures[i].Initialize(null);
            Destroy(_audioCaptures[i]);
        }
        _audioCaptures.Clear();
        while (_audio.TryDequeue(out _)) { }
        _pendingAudio = null;
        _lastFrame = null;
        if (_screen) { _screen.Release(); Destroy(_screen); }
        if (_scaled) { _scaled.Release(); Destroy(_scaled); }
        if (_frame) Destroy(_frame);
        _screen = null;
        _scaled = null;
        _frame = null;
    }

    private void OnDestroy()
    {
        Cancel();
    }

    private void OnDisable() { Cancel(); }
}

internal sealed class ReplayAudioCapture : MonoBehaviour
{
    private Action<float[], int> _capture;
    private AudioListener _listener;
    private volatile bool _listening;

    public void Initialize(Action<float[], int> capture)
    {
        if (!_listener) _listener = GetComponent<AudioListener>();
        _listening = _listener && _listener.enabled && _listener.gameObject.activeInHierarchy;
        _capture = capture;
    }

    private void Update()
    {
        _listening = _listener && _listener.enabled && _listener.gameObject.activeInHierarchy;
    }

    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (_listening) _capture?.Invoke(data, channels);
    }
}

public static class ReplayVideoExportSettings
{
    private const string DirectoryPreference = "GunDemo.Replays.VideoDirectory";
    private const string AndroidExportMoviesPreference = "GunDemo.Replays.AndroidExportMovies";
    private const string AndroidMediaUriPrefix = "GunDemo.Replays.AndroidMediaUri.";
    private const string MoviesFolderName = "Fading Zone";

    public static bool IsAndroidPlatform
    {
        get { return Application.platform == RuntimePlatform.Android; }
    }

    public static bool AndroidExportMovies
    {
        get { return PlayerPrefs.GetInt(AndroidExportMoviesPreference, 1) != 0; }
        set
        {
            PlayerPrefs.SetInt(AndroidExportMoviesPreference, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    public static string DownloadDirectory
    {
        get
        {
            string saved = PlayerPrefs.GetString(DirectoryPreference, string.Empty);
            if (!string.IsNullOrWhiteSpace(saved)) return saved;
            if (IsAndroidPlatform)
                return Path.Combine(Application.persistentDataPath, "ReplayVideos");
            string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            return Path.Combine(string.IsNullOrWhiteSpace(videos)
                ? Application.persistentDataPath : videos, MoviesFolderName);
        }
    }

    public static string AndroidPublicMoviesDirectory
    {
        get
        {
            if (!IsAndroidPlatform) return string.Empty;
            try
            {
                using (AndroidJavaClass environment = new AndroidJavaClass("android.os.Environment"))
                using (AndroidJavaObject directory = environment.CallStatic<AndroidJavaObject>(
                    "getExternalStoragePublicDirectory", "Movies"))
                {
                    if (directory != null)
                    {
                        string path = directory.Call<string>("getAbsolutePath");
                        if (!string.IsNullOrWhiteSpace(path)) return path;
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("读取安卓公共影片目录失败：" + exception.Message);
            }
            return Path.Combine(Application.persistentDataPath, "Movies");
        }
    }

    public static string AndroidMoviesDirectory
    {
        get { return Path.Combine(AndroidPublicMoviesDirectory, MoviesFolderName); }
    }

    public static bool AndroidMoviesExportAvailable
    {
        get
        {
            if (!IsAndroidPlatform) return false;
            if (GetAndroidSdkVersion() >= 29) return true;
            return IsPublicMoviesDirectoryWritable();
        }
    }

    private static bool IsPublicMoviesDirectoryWritable()
    {
        try
        {
            string directory = AndroidMoviesDirectory;
            Directory.CreateDirectory(directory);
            string probe = Path.Combine(directory, ".gundemo_write_probe");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static string DownloadLocationDisplay
    {
        get
        {
            if (IsAndroidPlatform && AndroidExportMovies && AndroidMoviesExportAvailable)
                return AndroidMoviesDirectory;
            return DownloadDirectory;
        }
    }

    public static string CreateOutputPath(AccountReplayRecord record)
    {
        if (record == null) throw new ArgumentNullException(nameof(record));
        string directory = Path.GetFullPath(DownloadDirectory);
        Directory.CreateDirectory(directory);
        string id = string.IsNullOrWhiteSpace(record.ReplayId) ? "replay" : record.ReplayId;
        foreach (char invalid in Path.GetInvalidFileNameChars()) id = id.Replace(invalid, '_');
        if (id.Length > 48) id = id.Substring(0, 48);
        string stem = "FadingZone_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + id;
        string path = Path.Combine(directory, stem + ".avi");
        int suffix = 1;
        while (File.Exists(path)) path = Path.Combine(directory, stem + "_" + suffix++ + ".avi");
        return path;
    }

    public static void RevealVideoFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath)) return;
#if UNITY_EDITOR
        UnityEditor.EditorUtility.RevealInFinder(fullPath);
#elif UNITY_STANDALONE_WIN
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "/select," + (char)34 + fullPath + (char)34,
            UseShellExecute = true
        });
#else
        if (IsAndroidPlatform)
        {
            TryOpenAndroidVideo(fullPath);
            return;
        }
        Application.OpenURL(new Uri(Path.GetDirectoryName(fullPath)).AbsoluteUri);
#endif
    }

    public static bool ChooseDownloadDirectory()
    {
        return ChooseDownloadDirectory(null);
    }

    public static bool ChooseDownloadDirectory(Action onChanged)
    {
        if (IsAndroidPlatform)
            return ReplayLocationPickerUI.Open(onChanged);
        string selected = string.Empty;
#if UNITY_EDITOR
        selected = UnityEditor.EditorUtility.OpenFolderPanel("选择回放视频下载地址", DownloadDirectory, string.Empty);
#elif UNITY_STANDALONE_WIN
        BrowseInfo browse = new BrowseInfo
        {
            Title = "选择回放视频下载地址",
            Flags = 0x0001 | 0x0010 | 0x0040
        };
        IntPtr item = SHBrowseForFolderW(ref browse);
        if (item != IntPtr.Zero)
        {
            try
            {
                StringBuilder path = new StringBuilder(32768);
                if (SHGetPathFromIDListW(item, path)) selected = path.ToString();
            }
            finally { Marshal.FreeCoTaskMem(item); }
        }
#endif
        if (string.IsNullOrWhiteSpace(selected)) return false;
        Directory.CreateDirectory(selected);
        PlayerPrefs.SetString(DirectoryPreference, Path.GetFullPath(selected));
        PlayerPrefs.Save();
        onChanged?.Invoke();
        return true;
    }

    public static string PublishDownloadedVideo(string videoPath)
    {
        if (!IsAndroidPlatform || !AndroidExportMovies || !AndroidMoviesExportAvailable ||
            string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
            return string.Empty;
        try
        {
            if (GetAndroidSdkVersion() >= 29) return PublishVideoToMediaStore(videoPath);
            return PublishVideoToLegacyMovies(videoPath);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("导出回放到系统影片目录失败：" + exception.Message);
            return string.Empty;
        }
    }

    private static int GetAndroidSdkVersion()
    {
        try
        {
            using (AndroidJavaClass version = new AndroidJavaClass("android.os.Build$VERSION"))
                return version.GetStatic<int>("SDK_INT");
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static AndroidJavaObject GetAndroidActivity()
    {
        using (AndroidJavaClass player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            return player.GetStatic<AndroidJavaObject>("currentActivity");
    }

    private static string PublishVideoToMediaStore(string videoPath)
    {
        AndroidJavaObject activity = GetAndroidActivity();
        if (activity == null) return string.Empty;
        string fileName = Path.GetFileName(videoPath);
        AndroidJavaObject resolver = null;
        AndroidJavaObject collection = null;
        AndroidJavaObject values = null;
        AndroidJavaObject uri = null;
        AndroidJavaObject output = null;
        AndroidJavaObject input = null;
        try
        {
            resolver = activity.Call<AndroidJavaObject>("getContentResolver");
            using (AndroidJavaClass media = new AndroidJavaClass("android.provider.MediaStore$Video$Media"))
                collection = media.GetStatic<AndroidJavaObject>("EXTERNAL_CONTENT_URI");
            values = new AndroidJavaObject("android.content.ContentValues");
            values.Call("put", "DISPLAY_NAME", fileName);
            values.Call("put", "MIME_TYPE", "video/x-msvideo");
            values.Call("put", "RELATIVE_PATH", "Movies/" + MoviesFolderName);
            uri = resolver.Call<AndroidJavaObject>("insert", collection, values);
            if (uri == null) return string.Empty;
            output = resolver.Call<AndroidJavaObject>("openOutputStream", uri);
            if (output == null)
            {
                resolver.Call<int>("delete", uri, null, null);
                return string.Empty;
            }
            input = new AndroidJavaObject("java.io.FileInputStream", videoPath);
            using (AndroidJavaClass fileUtils = new AndroidJavaClass("android.os.FileUtils"))
                fileUtils.CallStatic("copy", input, output);
            output.Call("flush");
            output.Call("close");
            output.Dispose();
            output = null;
            string uriText = uri.Call<string>("toString");
            if (!string.IsNullOrWhiteSpace(uriText))
            {
                PlayerPrefs.SetString(AndroidMediaUriPrefix + fileName, uriText);
                PlayerPrefs.Save();
            }
            return uriText ?? string.Empty;
        }
        finally
        {
            if (input != null) input.Dispose();
            if (output != null) output.Dispose();
            if (uri != null) uri.Dispose();
            if (values != null) values.Dispose();
            if (collection != null) collection.Dispose();
            if (resolver != null) resolver.Dispose();
            activity.Dispose();
        }
    }

    private static string PublishVideoToLegacyMovies(string videoPath)
    {
        string directory = Path.Combine(AndroidPublicMoviesDirectory, MoviesFolderName);
        Directory.CreateDirectory(directory);
        string destination = Path.Combine(directory, Path.GetFileName(videoPath));
        if (File.Exists(destination)) File.Delete(destination);
        File.Copy(videoPath, destination, true);
        return destination;
    }

    private static string EnsureAndroidVideoMediaUri(string videoPath)
    {
        try
        {
            if (!File.Exists(videoPath) || GetAndroidSdkVersion() < 29)
                return string.Empty;
            return PublishVideoToMediaStore(videoPath);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("准备安卓回放视频地址失败：" + exception.Message);
            return string.Empty;
        }
    }

    private static bool TryOpenAndroidVideo(string videoPath)
    {
        AndroidJavaObject activity = null;
        try
        {
            string fileName = Path.GetFileName(videoPath);
            string uriText = PlayerPrefs.GetString(AndroidMediaUriPrefix + fileName, string.Empty);
            if (string.IsNullOrWhiteSpace(uriText))
            {
                uriText = EnsureAndroidVideoMediaUri(videoPath);
            }
            activity = GetAndroidActivity();
            if (activity == null) return false;
            if (!string.IsNullOrWhiteSpace(uriText))
            {
                try
                {
                    using (AndroidJavaClass uriClass = new AndroidJavaClass("android.net.Uri"))
                    using (AndroidJavaObject uri = uriClass.CallStatic<AndroidJavaObject>("parse", uriText))
                    using (AndroidJavaObject intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW"))
                    using (AndroidJavaClass intentClass = new AndroidJavaClass("android.content.Intent"))
                    {
                        intent.Call<AndroidJavaObject>("setDataAndType", uri, "video/*");
                        intent.Call<AndroidJavaObject>("addFlags", 0x10000000 | 0x00000001 | 0x00000040);
                        using (AndroidJavaObject chooser = intentClass.CallStatic<AndroidJavaObject>(
                            "createChooser", intent, "选择应用打开回放视频"))
                        {
                            activity.Call("startActivity", chooser);
                        }
                    }
                    return true;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("打开安卓回放视频失败：" + exception.Message);
                }
            }
            string directory = Path.GetDirectoryName(videoPath);
            if (!string.IsNullOrWhiteSpace(directory) && TryOpenAndroidDirectory(activity, directory))
            {
                return true;
            }
            ShowAndroidToast(activity, "回放文件位置：" + videoPath);
            return false;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("打开安卓回放视频失败：" + exception.Message);
            return false;
        }
        finally
        {
            if (activity != null) activity.Dispose();
        }
    }

    private static bool TryOpenAndroidDirectory(AndroidJavaObject activity, string directory)
    {
        if (activity == null || string.IsNullOrWhiteSpace(directory)) return false;
        try
        {
            string moviesRoot = Path.GetFullPath(AndroidPublicMoviesDirectory);
            string full = Path.GetFullPath(directory);
            if (!full.Equals(moviesRoot, StringComparison.Ordinal) &&
                !full.StartsWith(moviesRoot + "/", StringComparison.Ordinal))
            {
                return false;
            }
            string suffix = full.Length > moviesRoot.Length ? full.Substring(moviesRoot.Length).Trim('/') : string.Empty;
            string relative = string.IsNullOrEmpty(suffix) ? "Movies" : "Movies/" + suffix;
            using (AndroidJavaClass documents = new AndroidJavaClass("android.provider.DocumentsContract"))
            using (AndroidJavaObject uri = documents.CallStatic<AndroidJavaObject>(
                "buildDocumentUri", "com.android.externalstorage.documents", "primary:" + relative))
            using (AndroidJavaObject intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW"))
            {
                intent.Call<AndroidJavaObject>("setDataAndType", uri, "vnd.android.document/directory");
                intent.Call<AndroidJavaObject>("addFlags", 0x10000000 | 0x00000001 | 0x00000040);
                activity.Call("startActivity", intent);
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void ShowAndroidToast(AndroidJavaObject activity, string message)
    {
        if (activity == null) return;
        try
        {
            using (AndroidJavaClass toastClass = new AndroidJavaClass("android.widget.Toast"))
            using (AndroidJavaObject toast = toastClass.CallStatic<AndroidJavaObject>(
                "makeText", activity, message, 1))
            {
                if (toast != null) toast.Call("show");
            }
        }
        catch (Exception)
        {
        }
    }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct BrowseInfo
    {
        public IntPtr Owner;
        public IntPtr Root;
        public IntPtr DisplayName;
        [MarshalAs(UnmanagedType.LPWStr)] public string Title;
        public uint Flags;
        public IntPtr Callback;
        public IntPtr Parameter;
        public int Image;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHBrowseForFolderW(ref BrowseInfo info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SHGetPathFromIDListW(IntPtr item, StringBuilder path);
#endif
}

internal sealed class ReplayAviWriter : IDisposable
{
    private struct IndexEntry
    {
        public string Id;
        public uint Flags;
        public uint Offset;
        public uint Size;
    }

    private readonly BinaryWriter _writer;
    private readonly List<IndexEntry> _index = new List<IndexEntry>();
    private readonly long _totalFramesPosition;
    private readonly long _videoLengthPosition;
    private readonly long _audioLengthPosition;
    private readonly long _movieList;
    private readonly long _movieOrigin;
    private bool _disposed;

    public int FrameCount { get; private set; }
    public long AudioBytes { get; private set; }

    public ReplayAviWriter(string path, int width, int height, int frameRate, int sampleRate)
    {
        if (width <= 0 || height <= 0 || width > short.MaxValue || height > short.MaxValue ||
            frameRate <= 0 || sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));
        _writer = new BinaryWriter(new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.Read), Encoding.ASCII);
        Tag("RIFF"); _writer.Write(0u); Tag("AVI ");
        long headers = BeginList("hdrl");
        Tag("avih"); _writer.Write(56u);
        _writer.Write((uint)(1000000 / frameRate));
        _writer.Write(0u); _writer.Write(0u); _writer.Write(0x10u);
        _totalFramesPosition = _writer.BaseStream.Position; _writer.Write(0u);
        _writer.Write(0u); _writer.Write(2u); _writer.Write((uint)(width * height * 3));
        _writer.Write(width); _writer.Write(height);
        for (int i = 0; i < 4; i++) _writer.Write(0u);
        long video = BeginList("strl");
        _videoLengthPosition = WriteStreamHeader("vids", "MJPG", 1, frameRate, 0, width, height);
        Tag("strf"); _writer.Write(40u); _writer.Write(40u);
        _writer.Write(width); _writer.Write(height);
        _writer.Write((ushort)1); _writer.Write((ushort)24); Tag("MJPG");
        _writer.Write((uint)(width * height * 3));
        _writer.Write(0u); _writer.Write(0u); _writer.Write(0u); _writer.Write(0u);
        EndList(video);
        long audio = BeginList("strl");
        _audioLengthPosition = WriteStreamHeader("auds", "\0\0\0\0", 4, sampleRate * 4, 4, 0, 0);
        Tag("strf"); _writer.Write(16u);
        _writer.Write((ushort)1); _writer.Write((ushort)2); _writer.Write(sampleRate);
        _writer.Write(sampleRate * 4); _writer.Write((ushort)4); _writer.Write((ushort)16);
        EndList(audio);
        EndList(headers);
        _movieList = BeginList("movi");
        _movieOrigin = _writer.BaseStream.Position - 4;
    }

    public void WriteFrame(byte[] jpeg)
    {
        if (jpeg == null || jpeg.Length == 0) throw new ArgumentException(nameof(jpeg));
        WriteChunk("00dc", jpeg, 0, jpeg.Length, 0x10u);
        FrameCount++;
    }

    public void WriteAudio(byte[] pcm, int offset, int count)
    {
        if (count % 4 != 0) throw new ArgumentException("音频样本未对齐。", nameof(count));
        if (count == 0) return;
        WriteChunk("01wb", pcm, offset, count, 0u);
        AudioBytes += count;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            EndList(_movieList);
            Tag("idx1"); _writer.Write(checked((uint)_index.Count * 16));
            for (int i = 0; i < _index.Count; i++)
            {
                IndexEntry entry = _index[i];
                Tag(entry.Id); _writer.Write(entry.Flags);
                _writer.Write(entry.Offset); _writer.Write(entry.Size);
            }
            Patch(_totalFramesPosition, (uint)FrameCount);
            Patch(_videoLengthPosition, (uint)FrameCount);
            Patch(_audioLengthPosition, checked((uint)(AudioBytes / 4)));
            Patch(4, checked((uint)(_writer.BaseStream.Length - 8)));
            _writer.Flush();
        }
        finally { _writer.Dispose(); }
    }

    private long WriteStreamHeader(string type, string handler, int scale, int rate,
        int sampleSize, int width, int height)
    {
        Tag("strh"); _writer.Write(56u); Tag(type); Tag(handler);
        _writer.Write(0u); _writer.Write((ushort)0); _writer.Write((ushort)0);
        _writer.Write(0u); _writer.Write(scale); _writer.Write(rate); _writer.Write(0u);
        long length = _writer.BaseStream.Position; _writer.Write(0u);
        _writer.Write((uint)Math.Max(8192, width * height * 3));
        _writer.Write(uint.MaxValue); _writer.Write(sampleSize);
        _writer.Write((short)0); _writer.Write((short)0);
        _writer.Write((short)width); _writer.Write((short)height);
        return length;
    }

    private void WriteChunk(string id, byte[] data, int offset, int count, uint flags)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ReplayAviWriter));
        long position = _writer.BaseStream.Position;
        if (position + count >= uint.MaxValue - 1048576)
            throw new IOException("回放视频超过 AVI 文件容量限制。");
        Tag(id); _writer.Write((uint)count); _writer.Write(data, offset, count);
        if ((count & 1) != 0) _writer.Write((byte)0);
        _index.Add(new IndexEntry
        {
            Id = id, Flags = flags,
            Offset = checked((uint)(position - _movieOrigin)), Size = (uint)count
        });
    }

    private long BeginList(string type)
    {
        long position = _writer.BaseStream.Position;
        Tag("LIST"); _writer.Write(0u); Tag(type);
        return position;
    }

    private void EndList(long position)
    {
        Patch(position + 4, checked((uint)(_writer.BaseStream.Position - position - 8)));
    }

    private void Patch(long position, uint value)
    {
        long current = _writer.BaseStream.Position;
        _writer.BaseStream.Position = position;
        _writer.Write(value);
        _writer.BaseStream.Position = current;
    }

    private void Tag(string value)
    {
        _writer.Write(Encoding.ASCII.GetBytes(value));
    }
}
