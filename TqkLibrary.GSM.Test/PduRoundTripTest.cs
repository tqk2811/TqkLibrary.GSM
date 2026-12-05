using TqkLibrary.GSM.PDU;

namespace TqkLibrary.GSM.Test
{
    [TestClass]
    public class PduRoundTripTest
    {
        const string Oa = "0B91488921436 5F7";
        const string UserData = "05C8329BFD06";//"Hello" GSM 7-bit

        static void AssertRoundTrip(string hex)
        {
            byte[] raw = Convert.FromHexString(hex.Replace(" ", string.Empty));
            Pdu pdu = Pdu.Parse(raw);
            Assert.AreEqual(Convert.ToHexString(raw), Convert.ToHexString((byte[])pdu));
        }

        [TestMethod]
        public void Deliver_WithLoopPrevention_WritesScts()
        {
            //SMS-DELIVER, TP-MMS + TP-LP (bit 3 is TP-LP for DELIVER, not TP-VPF)
            AssertRoundTrip("00 0C" + Oa + "0000" + "62112131000000" + UserData);
        }

        [TestMethod]
        public void Deliver_Plain_WritesScts()
        {
            AssertRoundTrip("00 04" + Oa + "0000" + "62112131000000" + UserData);
        }

        [TestMethod]
        public void Submit_EnhancedValidityPeriod_Writes7Octets()
        {
            AssertRoundTrip("00 09 00" + Oa + "0000" + "01020304050607" + UserData);
        }

        [TestMethod]
        public void Submit_RelativeValidityPeriod_Writes1Octet()
        {
            AssertRoundTrip("00 11 00" + Oa + "0000" + "AA" + UserData);
        }

        [TestMethod]
        public void Submit_AbsoluteValidityPeriod_Writes7Octets()
        {
            AssertRoundTrip("00 19 00" + Oa + "0000" + "62112131000000" + UserData);
        }

        [TestMethod]
        public void Submit_NoValidityPeriod_WritesNothing()
        {
            AssertRoundTrip("00 01 00" + Oa + "0000" + UserData);
        }
    }
}
