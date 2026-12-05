using TqkLibrary.GSM.Extended.Advances;
using TqkLibrary.GSM.Interfaces;

namespace TqkLibrary.GSM.Test
{
    [TestClass]
    public class CmtMessageReentrancyTest
    {
        sealed class FakeGsmClient : IGsmClient
        {
            public int CommandTimeout => 1000;
            public bool IsOpen => true;
            public string PortName => "FAKE";
#pragma warning disable CS0067
            public event Action<bool>? OnCommandResult;
            public event Action<string>? OnUnknowReceived;
            public event Action<string, int>? OnMeError;
            public event Action<string, int>? OnMsError;
            public event Action<ConnectDataEvent>? OnConnectDataEvent;
            public event Action<PromptEvent>? OnPromptEvent;
            public event Action<string>? OnLogCallback;
#pragma warning restore CS0067
            public event Action<GsmCommandResponse>? OnCommandResponse;
            public void Open() { }
            public void Dispose() { }

            public Task<GsmCommandResult> SendCommandAsync(string command, CancellationToken cancellationToken = default)
            {
                GsmCommandResult result = new GsmCommandResult();
                if (command.StartsWith("AT+CMGF?"))
                    result._CommandResponses.Add(new GsmCommandResponse("CMGF", new[] { "0" }, null));//PDU mode
                result.IsSuccess = true;
                return Task.FromResult(result);
            }

            public void RaiseCmt(string pduHex) => OnCommandResponse?.Invoke(new GsmCommandResponse("CMT", new[] { "", "0" }, pduHex));
        }

        //SMS-DELIVER with UDHI, UCS2, concatenated 8-bit reference
        static string Part(byte reference, byte index, char c)
            => "00" + "44" + "0B914889214365F7" + "0008" + "62112131000000"
             + "08" + "050003" + reference.ToString("X2") + "02" + index.ToString("X2") + ((int)c).ToString("X4");

        [TestMethod]
        [Timeout(10000)]
        public void Subscriber_WaitingForAnotherSms_DoesNotDeadlock()
        {
            FakeGsmClient client = new FakeGsmClient();
            using CMTMessage cmt = client.RegisterMessage();
            using ManualResetEventSlim secondReceived = new ManualResetEventSlim(false);
            int count = 0;
            bool secondSeenInsideFirst = false;
            cmt.OnSmsReceived += sms =>
            {
                if (Interlocked.Increment(ref count) == 1)
                {
                    //first SMS: the subscriber triggers/awaits another SMS before returning
                    client.RaiseCmt(Part(2, 1, 'C'));
                    client.RaiseCmt(Part(2, 2, 'D'));
                    secondSeenInsideFirst = secondReceived.Wait(3000);
                }
                else
                {
                    secondReceived.Set();
                }
            };

            client.RaiseCmt(Part(1, 1, 'A'));
            client.RaiseCmt(Part(1, 2, 'B'));

            SpinWait.SpinUntil(() => Volatile.Read(ref count) >= 2 && secondReceived.IsSet, 6000);
            Assert.IsTrue(secondSeenInsideFirst, "second multipart SMS was blocked by the subscriber of the first one");
        }
    }
}
