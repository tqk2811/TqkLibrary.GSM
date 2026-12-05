using Nito.AsyncEx;
using TqkLibrary.GSM.PDU;
using TqkLibrary.GSM.PDU.Enums;
using TqkLibrary.GSM.PDU.Interfaces;
using static TqkLibrary.GSM.Extended.CommandRequestCMGF;
using static TqkLibrary.GSM.Extended.CommandRequestCNMI;
using static TqkLibrary.GSM.Extended.CommandRequestCPMS;

namespace TqkLibrary.GSM.Extended.Advances
{
    /// <summary>
    /// 
    /// </summary>
    public static class CMTMessageExtension
    {
        /// <summary>
        /// 
        /// </summary>
        /// <param name="gsmClient"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        public static async Task<CMTMessage> RegisterMessageAsync(this IGsmClient gsmClient, CancellationToken cancellationToken = default)
        {
            if (await gsmClient.CNMI().WriteAsync(CNMI_Mode.Class2, CNMI_MT.SmsDeliver, cancellationToken).ConfigureAwait(false) &&
                await gsmClient.CPMS().WriteAsync(CPMS_MEMR.SM, cancellationToken).ConfigureAwait(false))
            {
                return new CMTMessage(gsmClient);
            }
            return null;
        }
        /// <summary>
        /// 
        /// </summary>
        /// <param name="gsmClient"></param>
        /// <returns></returns>
        public static CMTMessage RegisterMessage(this IGsmClient gsmClient)
            => new CMTMessage(gsmClient);
    }

    /// <summary>
    /// 
    /// </summary>
    public class CMTMessage : IDisposable
    {
        readonly IGsmClient gsmClient;
        /// <summary>
        /// 
        /// </summary>
        public event Action<ISms> OnSmsReceived;
        //key: sender + reference number + total parts, so two senders reusing a reference number do not get merged
        readonly Dictionary<(string Sender, UInt16 Reference, byte Total), List<Message>> pdu_cache = new Dictionary<(string Sender, UInt16 Reference, byte Total), List<Message>>();
        readonly AsyncLock asyncLock = new AsyncLock();
        /// <summary>
        /// 
        /// </summary>
        /// <param name="gsmClient"></param>
        public CMTMessage(IGsmClient gsmClient)
        {
            this.gsmClient = gsmClient;
            gsmClient.OnCommandResponse += GsmClient_OnCommandResponse;
        }
        /// <summary>
        /// 
        /// </summary>
        ~CMTMessage()
        {
            Dispose(false);
        }
        /// <summary>
        /// 
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
        private void Dispose(bool disposing)
        {
            gsmClient.OnCommandResponse -= GsmClient_OnCommandResponse;
        }


        private void GsmClient_OnCommandResponse(GsmCommandResponse commandData)
        {
            if ("CMT".Equals(commandData?.Command))
                ThreadPool.QueueUserWorkItem((o) => _GsmClient_OnCommandResponse(commandData));
        }

        private async void _GsmClient_OnCommandResponse(GsmCommandResponse commandData)
        {
            try
            {
                switch (await gsmClient.CMGF().ReadAsync())
                {
                    case MessageFormat.PduMode:
                        //[<alpha>],<length><CR><LF><pdu>
                        Pdu pdu = Pdu.TryParse(commandData.Data.HexStringToByteArray());
                        if (pdu?.PduHeader?.Type == PduType.SmsDeliver)
                        {
                            Message message = new Message(pdu);
                            if (message.IsSplit)
                            {
                                List<Message> completed = null;
                                using (await asyncLock.LockAsync().ConfigureAwait(false))
                                {
                                    IConcatenatedSms concatenatedSms = pdu.UserDataHeaderIndicator.UserData as IConcatenatedSms;
                                    var key = (message.SenderNumber, concatenatedSms.CSMSReferenceNumber, concatenatedSms.TotalNumberOfParts);
                                    if (!pdu_cache.TryGetValue(key, out List<Message> parts))
                                    {
                                        parts = new List<Message>();
                                        pdu_cache[key] = parts;
                                    }
                                    //a re-delivered part must not be counted twice
                                    if (!parts.Any(x => x.SplitIndex == message.SplitIndex))
                                        parts.Add(message);
                                    if (parts.Count == concatenatedSms.TotalNumberOfParts)
                                    {
                                        pdu_cache.Remove(key);
                                        completed = parts;
                                    }
                                }
                                //raise outside the lock: a subscriber that waits for another SMS must not deadlock
                                if (completed is not null)
                                    OnSmsReceived?.Invoke(new SmsPdu(completed));
                            }
                            else
                            {
                                SmsPdu smsPdu = new SmsPdu(message);
                                OnSmsReceived?.Invoke(smsPdu);
                            }
                        }
                        break;

                    case MessageFormat.TextMode:
                        // +CMT:<oa>,<alpha>,<scts>[,<tooa>,<fo>,<pid>,<dcs>,<sca>,<tosca>,<length>]<CR><LF><data>
                        if ((commandData.Arguments.Count() == 3 || commandData.Arguments.Count() == 10) && !string.IsNullOrWhiteSpace(commandData.Data))
                        {
                            Sms sms = new Sms();
                            sms.From = commandData.Arguments.FirstOrDefault()?.Trim('"');
                            //sms.AlphanumericRepresentation = commandData.Arguments.Skip(1).FirstOrDefault()?.Trim('"');
                            //<scts> is quoted "yy/MM/dd,hh:mm:ss±zz" (3GPP TS 27.005); timezone part is ignored
                            string scts = commandData.Arguments.Skip(2).FirstOrDefault()?.Trim().Trim('"');
                            if (scts?.Length >= 17 &&
                                DateTime.TryParseExact(scts.Substring(0, 17), "yy/MM/dd,HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime r))
                                sms.ArrivalTime = r;
                            sms.Message = commandData.Data;
                            OnSmsReceived?.Invoke(sms);
                        }
                        break;

                    default:
                        break;
                }
            }
            catch (Exception ex)
            {
#if DEBUG
                Console.WriteLine($"{ex.GetType().FullName}: {ex.Message}, {ex.StackTrace}");
#endif
            }
        }
        /// <summary>
        /// 
        /// </summary>
        public interface ISms
        {
            /// <summary>
            /// 
            /// </summary>
            string From { get; }
            /// <summary>
            /// 
            /// </summary>
            string Message { get; }
            /// <summary>
            /// 
            /// </summary>
            DateTime? ArrivalTime { get; }
        }

        internal class Sms : ISms
        {
            public string From { get; set; }

            public string Message { get; set; }

            public DateTime? ArrivalTime { get; set; }
        }

        internal class SmsPdu : ISms
        {
            readonly List<Message> messages = new List<Message>();
            public SmsPdu(Message message)
            {
                messages.Add(message ?? throw new ArgumentNullException(nameof(message)));
            }
            public SmsPdu(IEnumerable<Message> messages)
            {
                if (messages.Any(x => x == null || !x.IsSplit || x.SplitCount != messages.Count()) ||
                    messages.GroupBy(x => x.SplitId).Count() != 1 ||
                    messages.GroupBy(x => x.SplitIndex).Count() != messages.Count())
                    throw new InvalidOperationException($"messages is wrong");

                this.messages.AddRange(messages.OrderBy(x => x.SplitIndex));
            }

            public string From => messages.First().SenderNumber;
            public string Message => string.Join("", messages.Select(x => x.Content));
            public DateTime? ArrivalTime => messages.First().DateTime;
        }
    }
}
