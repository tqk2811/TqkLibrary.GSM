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
            byte[] dataWrite = null;
            Exception promptException = null;
            //handler is async void (runs on ThreadPool): never let an exception escape, it would crash the process
            Action<PromptEvent> action = async (PromptEvent promptEvent) =>
            {
                try
                {
                    using Stream stream = promptEvent.GetStream();
                    try
                    {
                        await stream.WriteAsync(dataWrite, 0, dataWrite.Length);
                    }
                    catch (Exception ex)
                    {
                        promptException = ex;//record before Ctrl+Z so the command result can not outrun it
                    }
                    finally
                    {
                        promptEvent.SendCtrlZ();
                    }
                }
                catch (Exception ex)
                {
                    promptException ??= ex;
                }
            };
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
                                dataWrite = Encoding.ASCII.GetBytes(pduHex);
                                try
                                {
                                    GsmClient.OnPromptEvent += action;

                                    gsmCommandResult = await base.WriteAsync(cancellationToken, tpduLength);
                                    if (promptException is not null) throw new IOException("Write sms data failed", promptException);
                                }
                                finally
                                {
                                    GsmClient.OnPromptEvent -= action;
                                }
                            }
                            return gsmCommandResult;
                        }

                    case MessageFormat.TextMode:
                        {
                            try
                            {
                                if (message.Any(x => !(x == 13 || (x >= 32 && x < 127))))
                                    throw new InvalidDataException($"message has invalid character");

                                dataWrite = Encoding.ASCII.GetBytes(message);
                                if (dataWrite.Length > 160)
                                    throw new InvalidDataException($"message is large than 160 bytes");

                                GsmClient.OnPromptEvent += action;

                                GsmCommandResult result = await base.WriteAsync(cancellationToken, destPhoneNumber.ToAtString());
                                if (promptException is not null) throw new IOException("Write sms data failed", promptException);
                                return result;
                            }
                            finally
                            {
                                GsmClient.OnPromptEvent -= action;
                            }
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
