using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TqkLibrary.GSM.Extensions;
using TqkLibrary.GSM.PDU;
using TqkLibrary.GSM.PDU.Enums;
using static TqkLibrary.GSM.PDU.UserDataHeaderIndicator;

namespace TqkLibrary.GSM.Test.PDU
{
    [TestClass]
    public class TestPduCreate
    {
        [TestMethod]
        public void Test1()
        {
            string message = "Hello SMSDeliverer.com!";
            string desNumber = "0381111111";

            var pdus = Pdu.Create(desNumber, message)
                .ToList();
        }
        [TestMethod]
        public void Test2()
        {
            string message = "Rút lui , không ra thêm sản phẩm nên có thời gian chau chuốt cho bản thân, nên nhìn người có tí cơ rồi , tay này chắc một vợt lũ ruồi bệp dí , còn ruồi cha chắc một vã";
            string desNumber = "0381111111";

            var pdus = Pdu.Create(desNumber, message)
                .ToList();
        }

        // SMSC(1) + first octet(1) + TP-MR(1) + TP-DA for "0381111111" (1+1+5) + TP-PID(1) + TP-DCS(1) + TP-VP relative(1)
        const int UdlIndex = 13;

        [TestMethod]
        public void Create_7Bit_HelloHello_SetsUdlInSeptets()
        {
            // 3GPP / dreamfabric example: "hellohello" => UDL 0A, UD E8329BFD4697D9EC37
            byte[] bytes = (byte[])Pdu.Create("0381111111", "hellohello").Single();
            byte[] expected = new byte[] { 0x0A, 0xE8, 0x32, 0x9B, 0xFD, 0x46, 0x97, 0xD9, 0xEC, 0x37 };
            CollectionAssert.AreEqual(expected, bytes.Skip(UdlIndex).ToArray());
        }

        [TestMethod]
        public void Create_7Bit_EightChars_NoTrailingOctet()
        {
            byte[] bytes = (byte[])Pdu.Create("0381111111", "abcdefgh").Single();
            Assert.AreEqual(8, bytes[UdlIndex]);
            Assert.AreEqual(7, bytes.Length - UdlIndex - 1);// ceil(8*7/8)
        }

        [TestMethod]
        public void GetBytes_SubmitWithValidityPeriodNotPresent_WritesNoVpOrScts()
        {
            Pdu pdu = Pdu.Create("0381111111", "abcdefgh").Single();
            int lengthWithVp = ((byte[])pdu).Length;
            pdu.PduHeader.ValidityPeriodFormat = ValidityPeriodFormat.NotPresent;
            byte[] bytes = (byte[])pdu;
            Assert.AreEqual(lengthWithVp - 1, bytes.Length);// only the 1-octet relative TP-VP is dropped
            Assert.AreEqual(8, bytes[UdlIndex - 1]);
        }

        [TestMethod]
        public void Create_7Bit_Concatenated_UdlIncludesUdhAndFillBits()
        {
            string message = string.Concat(Enumerable.Range(0, 200).Select(x => (char)('a' + x % 26)));
            List<Pdu> pdus = Pdu.Create("0381111111", message).ToList();
            Assert.AreEqual(2, pdus.Count);

            StringBuilder decoded = new StringBuilder();
            foreach (Pdu pdu in pdus)
            {
                byte[] bytes = (byte[])pdu;
                byte[] ud = bytes.Skip(UdlIndex + 1).ToArray();
                int udl = bytes[UdlIndex];
                Assert.AreEqual(5, ud[0]);// UDHL of 8-bit concat IE
                int textSeptets = message.Length > 153 && decoded.Length == 0 ? 153 : message.Length - 153;
                Assert.AreEqual(7 + textSeptets, udl);// 6 octets UDH + 1 fill bit = 7 septets
                Assert.AreEqual((udl * 7 + 7) / 8, ud.Length);
                // text septets start at septet boundary 7 (bit 49)
                for (int s = 7; s < udl; s++)
                {
                    int bit = s * 7;
                    int v = ud[bit / 8] >> (bit % 8);
                    if (bit % 8 > 1) v |= ud[bit / 8 + 1] << (8 - bit % 8);
                    decoded.Append((char)(v & 0x7F));
                }
            }
            Assert.AreEqual(message, decoded.ToString());
        }

        [TestMethod]
        public void ToPduModeHex_UppercaseHex_TpduLengthExcludesSmsc()
        {
            Pdu pdu = Pdu.Create("0381111111", "hellohello").Single();
            byte[] bytes = (byte[])pdu;
            string hex = pdu.ToPduModeHex(out int tpduLength);
            Assert.AreEqual(bytes.Length * 2, hex.Length);
            Assert.AreEqual(hex.ToUpperInvariant(), hex);
            Assert.IsTrue(hex.All(Uri.IsHexDigit));
            Assert.IsTrue(hex.EndsWith("0AE8329BFD4697D9EC37"));
            Assert.AreEqual(bytes.Length - 1, tpduLength);// SMSC length octet = 00
        }

        [TestMethod]
        public void Create_Ucs2_Concatenated_UdlInOctetsIncludesUdh()
        {
            string message = new string('ư', 100);
            List<Pdu> pdus = Pdu.Create("0381111111", message).ToList();
            Assert.AreEqual(2, pdus.Count);
            byte[] bytes = (byte[])pdus[0];
            Assert.AreEqual(6 + 67 * 2, bytes[UdlIndex]);
            Assert.AreEqual(bytes[UdlIndex], bytes.Length - UdlIndex - 1);
            bytes = (byte[])pdus[1];
            Assert.AreEqual(6 + 33 * 2, bytes[UdlIndex]);
            Assert.AreEqual(bytes[UdlIndex], bytes.Length - UdlIndex - 1);
        }
    }
}
