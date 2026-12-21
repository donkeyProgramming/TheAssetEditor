using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace AssetEditor.Services
{
    /// <summary>Hands a file opened from Windows to the AssetEditor already running, so that it isn't opened in a second copy.
    /// Only copies of the same exe hand files to each other, so an installed AssetEditor and a development build stay apart.
    /// The copy that started first receives the files, and when it closes the next one takes over.</summary>
    public sealed class RunningInstance : IDisposable
    {
        private const int MaxPathBytes = 64 * 1024;
        private const byte Accepted = 1;
        private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);
        private static readonly string Key = CreateKey();
        private static readonly string MutexName = $@"Local\TheAssetEditor.RunningInstance.{Key}";
        private static readonly string PipeName = $"TheAssetEditor.RunningInstance.{Key}";

        private readonly ILogger _logger = Logging.Create<RunningInstance>();
        private readonly CancellationTokenSource _cancellationTokenSource = new();
        private readonly List<string> _pendingPaths = [];
        private readonly object _syncLock = new();

        private Mutex? _mutex;
        private Thread? _ownerThread;
        private Action<string>? _open;

        /// <summary>Sends the path to the running copy and waits for it to take it. False when no copy is running or it
        /// didn't answer, so this copy opens the file itself.</summary>
        public static bool HandOver(string path)
        {
            if (Mutex.TryOpenExisting(MutexName, out var mutex) == false)
                return false;
            mutex.Dispose();

            var logger = Logging.Create<RunningInstance>();
            try
            {
                using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
                pipe.Connect(ConnectTimeout);

                // This copy was started by the user, so it may bring a window to the front; this passes that on
                AllowSetForegroundWindow(AnyProcess);

                var pathBytes = Encoding.UTF8.GetBytes(path);
                pipe.Write(BitConverter.GetBytes(pathBytes.Length));
                pipe.Write(pathBytes);
                pipe.Flush();

                var isAccepted = pipe.ReadByte() == Accepted;
                logger.Here().Information($"Handing '{path}' to the running AssetEditor {(isAccepted ? "succeeded" : "was refused")}");
                return isAccepted;
            }
            catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException)
            {
                logger.Here().Warning(exception, $"Handing '{path}' to the running AssetEditor failed, so it is opened here");
                return false;
            }
        }

        // The mutex is made here, so that a copy started straight after this one already sees it
        public void Start()
        {
            var mutex = new Mutex(false, MutexName);
            _mutex = mutex;
            _ownerThread = new Thread(() => RunOwnerLoop(mutex))
            {
                IsBackground = true,
                Name = "AssetEditor running instance"
            };
            _ownerThread.Start();
        }

        /// <summary>Files received before this are kept until AssetEditor has finished starting, then opened.</summary>
        public void StartOpening(Action<string> open)
        {
            List<string> pendingPaths;
            lock (_syncLock)
            {
                _open = open;
                pendingPaths = [.. _pendingPaths];
                _pendingPaths.Clear();
            }

            foreach (var path in pendingPaths)
                open(path);
        }

        private void Receive(string path)
        {
            Action<string>? open;
            lock (_syncLock)
            {
                open = _open;
                if (open == null)
                    _pendingPaths.Add(path);
            }

            open?.Invoke(path);
        }

        private void RunOwnerLoop(Mutex mutex)
        {
            var cancellationToken = _cancellationTokenSource.Token;
            try
            {
                var ownsMutex = false;
                try
                {
                    int waitResult;
                    try
                    {
                        waitResult = WaitHandle.WaitAny([mutex, cancellationToken.WaitHandle]);
                    }
                    catch (AbandonedMutexException exception) when (exception.MutexIndex == 0)
                    {
                        // The copy that owned it closed without releasing it, and Windows gives it to this thread
                        waitResult = 0;
                    }

                    if (waitResult != 0)
                        return;

                    ownsMutex = true;
                    _logger.Here().Information("Receiving files opened from Windows");

                    // A mutex must be released by the thread that took it, so this thread waits for the pipe's loop
                    RunPipeLoopAsync(cancellationToken).GetAwaiter().GetResult();
                }
                finally
                {
                    if (ownsMutex)
                        mutex.ReleaseMutex();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                _logger.Here().Error(exception, "Receiving files opened from Windows stopped");
            }
        }

        private async Task RunPipeLoopAsync(CancellationToken cancellationToken)
        {
            while (cancellationToken.IsCancellationRequested == false)
            {
                try
                {
                    await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync(cancellationToken);

                    using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    readTimeout.CancelAfter(ReadTimeout);
                    var path = await ReadPathAsync(pipe, readTimeout.Token);
                    if (path == null)
                        continue;

                    Receive(path);
                    await pipe.WriteAsync(new[] { Accepted }, cancellationToken);
                    await pipe.FlushAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception) when (exception is IOException or OperationCanceledException)
                {
                    _logger.Here().Warning(exception, "A file opened from Windows couldn't be received");
                }
            }
        }

        private async Task<string?> ReadPathAsync(Stream pipe, CancellationToken cancellationToken)
        {
            var lengthBytes = new byte[sizeof(int)];
            await pipe.ReadExactlyAsync(lengthBytes, cancellationToken);
            var length = BitConverter.ToInt32(lengthBytes);
            if (length <= 0 || length > MaxPathBytes)
            {
                _logger.Here().Warning($"Refused a file opened from Windows with a path of {length} bytes");
                return null;
            }

            var pathBytes = new byte[length];
            await pipe.ReadExactlyAsync(pathBytes, cancellationToken);
            return Encoding.UTF8.GetString(pathBytes);
        }

        // Named after the exe's path, which Windows doesn't allow in a mutex or pipe name
        private static string CreateKey()
        {
            var executablePath = Path.GetFullPath(Environment.ProcessPath ?? AppContext.BaseDirectory).ToUpperInvariant();
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(executablePath));
            return Convert.ToHexString(hash, 0, 16);
        }

        public void Dispose()
        {
            _cancellationTokenSource.Cancel();
            // Left to the finaliser if the thread is still using them
            if (_ownerThread != null && _ownerThread.Join(TimeSpan.FromSeconds(2)) == false)
                return;
            _mutex?.Dispose();
            _cancellationTokenSource.Dispose();
        }

        private const int AnyProcess = -1;

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);
    }
}
