namespace TqkLibrary.GSM.PDU
{
    /// <summary>
    /// 
    /// </summary>
    public class ServiceCentreTimeStamp
    {
        /// <summary>
        /// 
        /// </summary>
        /// <param name="buff"></param>
        public ServiceCentreTimeStamp(byte[] buff)
        {
            if (buff is null)
                throw new ArgumentNullException(nameof(buff));
            if (buff.Length != 7)
                throw new InvalidDataException($"{nameof(buff)} array must be length = 7");

            _buff = buff.ToArray();
        }
        /// <summary>
        /// 
        /// </summary>
        public ServiceCentreTimeStamp(DateTime dateTime)
        {
            TimeStamp = dateTime;
        }

        byte[] _buff = new byte[7];

        /// <summary>
        /// 
        /// </summary>
        public DateTime TimeStamp
        {
            get
            {
                return ParseDateTime(_buff);
            }
            set
            {
                _buff = DateTimeToBuffer(value, TimeZoneInfo);
            }
        }
        /// <summary>
        /// default <see cref="TimeZoneInfo.Local"/>
        /// </summary>
        public TimeZoneInfo TimeZoneInfo { get; set; } = TimeZoneInfo.Local;

        /// <summary>
        /// 
        /// </summary>
        /// <returns></returns>
        public IEnumerable<byte> GetData()
        {
            return _buff;
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="bytes"></param>
        /// <returns></returns>
        public static DateTime ParseDateTime(byte[] bytes)
        {
            string time = bytes.DecimalSemiOctetsToString();
            byte timeZone = bytes.Last();
            bool timeZoneIsNegative = false;
            if ((timeZone & 0b00001000) == 0b00001000)
            {
                timeZone = (byte)(timeZone & 0b11110111);
                timeZoneIsNegative = true;
            }
            int timeInQuad = int.Parse(new string(timeZone.ToString("x2").Reverse().ToArray()));
            int offsetMinutes = timeInQuad * 15;//keep :30/:45 offsets

            DateTime dateTime = DateTime.ParseExact(
                $"20{time.Substring(0, time.Length - 2)}{(timeZoneIsNegative ? "-" : "+")}{offsetMinutes / 60:00}{offsetMinutes % 60:00}",
                "yyyyMMddHHmmssK",
                System.Globalization.CultureInfo.InvariantCulture);

            return dateTime;
        }
        /// <summary>
        /// 
        /// </summary>
        /// <returns></returns>
        public static byte[] DateTimeToBuffer(DateTime dateTime, TimeZoneInfo timeZoneInfo = null)
        {
            if (timeZoneInfo is null)
                timeZoneInfo = TimeZoneInfo.Local;

            TimeSpan timeZone = timeZoneInfo.BaseUtcOffset;
            bool timeZoneIsNegative = timeZone < TimeSpan.Zero;
            int timeInQuad = (int)Math.Abs(timeZone.TotalMinutes) / 15;

            byte[] buffer = new byte[7];

            byte[] buff_time = dateTime.ToString("yyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture).ToDecimalSemiOctets();
            Array.Copy(buff_time, buffer, 6);

            buffer[6] = (byte)Convert.ToInt32(new string(timeInQuad.ToString("00", System.Globalization.CultureInfo.InvariantCulture).Reverse().ToArray()), 16);
            if (timeZoneIsNegative)
            {
                buffer[6] = (byte)(buffer[6] | 0b00001000);
            }

            return buffer;
        }
    }
}
