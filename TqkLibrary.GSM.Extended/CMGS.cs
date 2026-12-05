using TqkLibrary.GSM.PDU;
using static TqkLibrary.GSM.Extended.CommandRequestCMGF;

namespace TqkLibrary.GSM.Extended
{
    /// <summary>
    /// 
    /// </summary>
    public class CommandRequestCMGS : CommandRequest
    {
        internal CommandRequestCMGS(IGsmClient gsmClient) : base(gsmClient, "CMGS")
        {
        }

        /// <summary>
        /// 
        /// </summary>
        public TimeSpan ValidityPeriod { get; set; } = TimeSpan.Zero;

        /// <summary>
        /// 
        /// </summary>
        public MessageFormat? ForceFormat { get; set; } = null;

        /// <summary>
        /// 
        /// </summary>
        /// <param name="destPhoneNumber"></param>
        /// <param name="message"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        /// <exception cref="NotSupportedException"></exception>
        public async Task<GsmCommandResult> WriteAsync(string destPhoneNumber, string message, CancellationToken cancellationToken = default)
        {
            MessageFormat? currentMessageFormat = await GsmClient.CMGF().ReadAsync(cancellationToken);
            if (currentMessageFormat.HasValue && ForceFormat.HasValue)
            {
                await GsmClient.CMGF().WriteAsync(ForceFormat.Value, cancellationToken);
            }
            try
            {
                MessageFormat? _currentMessageFormat = await GsmClient.CMGF().ReadAsync(cancellationToken);
                switch (_currentMessageFormat)
                {
                    case MessageFormat.PduMode:
                        {
                            List<Pdu> pdus = Pdu.Create(destPhoneNumber, message, this.ValidityPeriod).ToList();
                            GsmCommandResult gsmCommandResult = null;
                            foreach (var pdu in pdus)
                            {
                                //3GPP TS 27.005: PDU is sent as hex, <length> = TPDU octets without the SMSC part
                                string pduHex = pdu.ToPduModeHex(out int tpduLength);
                                PromptSession session = new PromptSession(Encoding.ASCII.GetBytes(pduHex), cancellationToken);
                                gsmCommandResult = await session.SendAsync(GsmClient, () => base.WriteAsync(cancellationToken, tpduLength));
                            }
                            return gsmCommandResult;
                        }

                    case MessageFormat.TextMode:
                        {
                            if (message.Any(x => !(x == 13 || (x >= 32 && x < 127))))
                                throw new InvalidDataException($"message has invalid character");

                            byte[] dataWrite = Encoding.ASCII.GetBytes(message);
                            if (dataWrite.Length > 160)
                                throw new InvalidDataException($"message is large than 160 bytes");

                            PromptSession session = new PromptSession(dataWrite, cancellationToken);
                            return await session.SendAsync(GsmClient, () => base.WriteAsync(cancellationToken, destPhoneNumber.ToAtString()));
                        }

                    default:
                        throw new NotSupportedException(_currentMessageFormat?.ToString());
                }
            }
            finally
            {
                if (currentMessageFormat.HasValue && ForceFormat.HasValue && currentMessageFormat.Value != ForceFormat.Value)
                {
                    //restore without the caller token: a cancelled send must still put the modem back to its format
                    await GsmClient.CMGF().WriteAsync(currentMessageFormat.Value, CancellationToken.None);
                }
            }
        }

        /// <summary>
        /// One AT+CMGS exchange: writes the body at the "> " prompt and ends it with Ctrl+Z,
        /// or with ESC (abort, nothing is sent) when writing fails or the send is cancelled/fails while at the prompt,
        /// so the modem leaves the prompt and does not swallow the next AT command as SMS text.
        /// </summary>
        sealed class PromptSession
        {
            readonly byte[] _data;
            readonly CancellationToken _cancellationToken;
            PromptEvent _promptEvent;
            Exception _promptException;
            int _terminated;
            int _aborted;

            public PromptSession(byte[] data, CancellationToken cancellationToken)
            {
                _data = data;
                _cancellationToken = cancellationToken;
            }

            public async Task<GsmCommandResult> SendAsync(IGsmClient gsmClient, Func<Task<GsmCommandResult>> send)
            {
                gsmClient.OnPromptEvent += OnPrompt;
                try
                {
                    GsmCommandResult result;
                    try
                    {
                        result = await send();
                    }
                    catch (Exception)
                    {
                        //cancelled/timeout/error: if the modem is still at the prompt, leave it with ESC
                        Volatile.Write(ref _aborted, 1);
                        SendEsc();
                        Exception promptException = Volatile.Read(ref _promptException);
                        //the write failure is the root cause, not the timeout that followed it
                        if (promptException is not null) throw new IOException("Write sms data failed", promptException);
                        throw;
                    }
                    Exception exception = Volatile.Read(ref _promptException);
                    if (exception is not null) throw new IOException("Write sms data failed", exception);
                    return result;
                }
                finally
                {
                    gsmClient.OnPromptEvent -= OnPrompt;
                }
            }

            //handler is async void (runs on ThreadPool): never let an exception escape, it would crash the process
            async void OnPrompt(PromptEvent promptEvent)
            {
                try
                {
                    Volatile.Write(ref _promptEvent, promptEvent);
                    if (_cancellationToken.IsCancellationRequested || Volatile.Read(ref _aborted) == 1)
                    {
                        SendEsc();
                        return;
                    }
                    using (Stream stream = promptEvent.GetStream())
                    {
                        await stream.WriteAsync(_data, 0, _data.Length, _cancellationToken);
                    }
                    if (Interlocked.CompareExchange(ref _terminated, 1, 0) == 0)
                        promptEvent.SendCtrlZ();
                }
                catch (Exception ex)
                {
                    //record before ESC so the command result can not outrun it
                    if (!(ex is OperationCanceledException && _cancellationToken.IsCancellationRequested))
                        Interlocked.CompareExchange(ref _promptException, ex, null);
                    SendEsc();
                }
            }

            void SendEsc()
            {
                PromptEvent promptEvent = Volatile.Read(ref _promptEvent);
                if (promptEvent is null || Interlocked.CompareExchange(ref _terminated, 1, 0) != 0)
                    return;
                try
                {
                    promptEvent.SendEsc();
                }
                catch
                {
                    //port is gone: the original error is reported instead
                }
            }
        }
    }
    /// <summary>
    /// 
    /// </summary>
    public static class CommandRequestCMGSExtension
    {
        /// <summary>
        /// Send Message
        /// </summary>
        /// <param name="gsmClient"></param>
        /// <returns></returns>
        public static CommandRequestCMGS CMGS(this IGsmClient gsmClient) => new CommandRequestCMGS(gsmClient);
    }
}
