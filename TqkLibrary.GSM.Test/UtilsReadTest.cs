using System.IO;

namespace TqkLibrary.GSM.Test
{
    [TestClass]
    public class UtilsReadTest
    {
        [TestMethod]
        [Timeout(5000)]
        public void Read_StreamEndsEarly_ThrowsEndOfStream()
        {
            using MemoryStream ms = new MemoryStream(new byte[] { 1, 2, 3 });
            Assert.ThrowsException<EndOfStreamException>(() => ms.Read(10));
        }
    }
}
