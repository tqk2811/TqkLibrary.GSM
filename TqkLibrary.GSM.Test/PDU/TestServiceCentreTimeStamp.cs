using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TqkLibrary.GSM.Extensions;
using TqkLibrary.GSM.PDU;
using TqkLibrary.GSM.PDU.Enums;

namespace TqkLibrary.GSM.Test.PDU
{
    [TestClass]
    public class TestServiceCentreTimeStamp
    {
        [TestMethod]
        public void Test()
        {
            //remove mili second or lower for check Assert
            var str_time = DateTime.Now.ToString();
            var time = DateTime.Parse(str_time);

            var buffer = ServiceCentreTimeStamp.DateTimeToBuffer(time);
            var parse = ServiceCentreTimeStamp.ParseDateTime(buffer);
            Assert.IsTrue(parse.Equals(time));
        }

        [TestMethod]
        public void ParseDateTime_HalfHourOffset_NonGregorianCulture()
        {
            var old = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("th-TH");
                //2024-01-02 10:00:00, +05:30 = 22 quarters (semi-octet 0x22)
                byte[] buffer = new byte[] { 0x42, 0x10, 0x20, 0x01, 0x00, 0x00, 0x22 };
                DateTime parse = ServiceCentreTimeStamp.ParseDateTime(buffer);
                Assert.AreEqual(new DateTime(2024, 1, 2, 4, 30, 0, DateTimeKind.Utc), parse.ToUniversalTime());
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = old;
            }
        }

        [TestMethod]
        public void DateTimeToBuffer_SingleDigitQuarters_EncodedAsSemiOctets()
        {
            TimeZoneInfo plus2 = TimeZoneInfo.CreateCustomTimeZone("plus2", TimeSpan.FromHours(2), "plus2", "plus2");
            byte[] buffer = ServiceCentreTimeStamp.DateTimeToBuffer(new DateTime(2024, 1, 2, 10, 0, 0), plus2);
            Assert.AreEqual(0x80, buffer[6]);//8 quarters => digits "08" => low nibble 0, high nibble 8
        }
    }
}
