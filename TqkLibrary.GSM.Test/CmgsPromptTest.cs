using System.Collections.Concurrent;
using System.IO;
using TqkLibrary.GSM.Exceptions;
using TqkLibrary.GSM.Extended;
using TqkLibrary.GSM.Interfaces;
using static TqkLibrary.GSM.Extended.CommandRequestCMGF;

namespace TqkLibrary.GSM.Test
{
    [TestClass]
    public class CmgsPromptTest
    {
        /// <summary>Records every byte/command reaching the "modem" in order.</summary>
        sealed class ModemLog
        {
            public readonly ConcurrentQueue<string> Items = new ConcurrentQueue<string>();
            public readonly TaskCompletionSource<string> Terminator = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource<bool> WriteStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            public void Add(string s) => Items.Enqueue(s);
        }

        sealed class PromptStream : Stream
        {
            readonly ModemLog _log;
            readonly Func<CancellationToken, Task> _write;
            readonly bool _writeByteThrows;
            public PromptStream(ModemLog log, Func<CancellationToken, Task> write, bool writeByteThrows)
            {
                _log = log; _write = write; _writeByteThrows = writeByteThrows;
            }
            public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                _log.WriteStarted.TrySetResult(true);
                await _write(cancellationToken);
                _log.Add("DATA");
            }
            public override void WriteByte(byte value)
            {
                if (_writeByteThrows) throw new IOException("port closed");
                string s = value switch { 0x1b => "ESC", 0x1a => "CTRLZ", _ => value.ToString() };
                _log.Add(s);
                _log.Terminator.TrySetResult(s);
            }
            public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer, offset, count).GetAwaiter().GetResult();
            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
        }

        sealed class FakeGsmClient : IGsmClient
        {
            readonly ModemLog _log;
            readonly PromptStream _stream;
            readonly Func<ModemLog, CancellationToken, Task<bool>> _cmgsBehavior;
            int _mode = (int)MessageFormat.PduMode;
            public FakeGsmClient(ModemLog log, PromptStream stream, Func<ModemLog, CancellationToken, Task<bool>> cmgsBehavior)
            {
                _log = log; _stream = stream; _cmgsBehavior = cmgsBehavior;
            }
            public int CommandTimeout => 1000;
            public bool IsOpen => true;
            public string PortName => "FAKE";
#pragma warning disable CS0067
            public event Action<bool>? OnCommandResult;
            public event Action<GsmCommandResponse>? OnCommandResponse;
            public event Action<string>? OnUnknowReceived;
            public event Action<string, int>? OnMeError;
            public event Action<string, int>? OnMsError;
            public event Action<ConnectDataEvent>? OnConnectDataEvent;
            public event Action<string>? OnLogCallback;
#pragma warning restore CS0067
            public event Action<PromptEvent>? OnPromptEvent;
            public void Open() { }
            public void Dispose() { }

            public async Task<GsmCommandResult> SendCommandAsync(string command, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                command = command.TrimEnd('\r', '\n');
                _log.Add(command);
                GsmCommandResult result = new GsmCommandResult();
                if (command == "AT+CMGF?")
                {
                    result._CommandResponses.Add(new GsmCommandResponse("CMGF", new[] { _mode.ToString() }, null));
                    result.IsSuccess = true;
                }
                else if (command.StartsWith("AT+CMGF="))
                {
                    _mode = int.Parse(command.Substring("AT+CMGF=".Length));
                    result.IsSuccess = true;
                }
                else if (command.StartsWith("AT+CMGS="))
                {
                    PromptEvent promptEvent = new PromptEvent(_stream, _ => { });
                    ThreadPool.QueueUserWorkItem(_ => OnPromptEvent?.Invoke(promptEvent));
                    result.IsSuccess = await _cmgsBehavior(_log, cancellationToken);
                }
                return result;
            }
        }

        [TestMethod]
        [Timeout(10000)]
        public async Task WriteFails_LinkAlive_SendsEscAndThrowsIOException()
        {
            ModemLog log = new ModemLog();
            PromptStream stream = new PromptStream(log, _ => throw new IOException("write failed"), false);
            //modem answers OK once the prompt is terminated (ESC or Ctrl+Z)
            FakeGsmClient client = new FakeGsmClient(log, stream, async (l, ct) => { await l.Terminator.Task; return true; });

            await Assert.ThrowsExceptionAsync<IOException>(() => client.CMGS().WriteAsync("0123456789", "hello"));

            Assert.IsTrue(log.Items.Contains("ESC"), string.Join(",", log.Items));
            Assert.IsFalse(log.Items.Contains("CTRLZ"), "Ctrl+Z would send a truncated SMS: " + string.Join(",", log.Items));
        }

        [TestMethod]
        [Timeout(10000)]
        public async Task WriteFails_LinkDead_ThrowsIOExceptionNotTimeout()
        {
            ModemLog log = new ModemLog();
            PromptStream stream = new PromptStream(log, _ => throw new IOException("write failed"), true);
            //modem never answers: the command ends in a timeout
            FakeGsmClient client = new FakeGsmClient(log, stream, async (l, ct) =>
            {
                await Task.Delay(300, ct);
                throw new GsmCommandTimeoutException("AT+CMGS");
            });

            Exception? caught = null;
            try { await client.CMGS().WriteAsync("0123456789", "hello"); }
            catch (Exception ex) { caught = ex; }

            Assert.IsInstanceOfType(caught, typeof(IOException), caught?.ToString());
        }

        [TestMethod]
        [Timeout(10000)]
        public async Task Cancelled_AtPrompt_SendsEscBeforeRestoringCmgf()
        {
            ModemLog log = new ModemLog();
            //writing the body hangs until cancelled (slow/blocked port)
            PromptStream stream = new PromptStream(log, ct => Task.Delay(Timeout.Infinite, ct), false);
            FakeGsmClient client = new FakeGsmClient(log, stream, async (l, ct) => { await Task.Delay(Timeout.Infinite, ct); return true; });
            using CancellationTokenSource cts = new CancellationTokenSource();

            var cmgs = client.CMGS();
            cmgs.ForceFormat = MessageFormat.TextMode;
            Task task = cmgs.WriteAsync("0123456789", "hello", cts.Token);
            await log.WriteStarted.Task;
            cts.Cancel();

            Exception? caught = null;
            try { await task; }
            catch (Exception ex) { caught = ex; }

            Assert.IsInstanceOfType(caught, typeof(OperationCanceledException), caught?.ToString());
            List<string> items = log.Items.ToList();
            int esc = items.IndexOf("ESC");
            int restore = items.IndexOf("AT+CMGF=0");
            Assert.IsTrue(restore >= 0, string.Join(",", items));
            Assert.IsTrue(esc >= 0 && esc < restore, "ESC must leave the prompt before AT+CMGF restore: " + string.Join(",", items));
            Assert.IsFalse(items.Contains("CTRLZ"), string.Join(",", items));
        }
    }
}
