/*
Original https://github.com/wi1dcard/sms-decoder
Edit: tqk2811
 */
namespace TqkLibrary.GSM.PDU
{
    /// <summary>
    /// http://www.gsm-modem.de/sms-pdu-mode.html
    /// </summary>
    public class Pdu
    {
        private Pdu()
        {

        }
        /// <summary>
        /// 
        /// </summary>
        public byte SmscByteLength { get; private set; }
        /// <summary>
        /// 
        /// </summary>
        public byte SmscType { get; private set; }
        /// <summary>
        /// 
        /// </summary>
        public byte[] SmscNumber { get; private set; }
        /// <summary>
        /// 
        /// </summary>
        public PduHeader PduHeader { get; private set; }

        /// <summary>
        /// <see cref="OriginatingAddress"/> for <see cref="PduType.SmsDeliver"/><br>
        /// </br><see cref="DestinationAddress"/> for <see cref="PduType.SmsSubmit"/>
        /// </summary>
        public IAddress Address { get; private set; }

        /// <summary>
        /// TP-PID
        /// </summary>
        public byte ProtocalIdentifier { get; private set; }
        /// <summary>
        /// TP-DCS
        /// </summary>
        public DataCodingScheme DataCodingScheme { get; private set; }
        /// <summary>
        /// TP-SCTS (SMS-DELIVER) or the 7-octet TP-VP of SMS-SUBMIT with <see cref="ValidityPeriodFormat.PresentAndSemiOctetRepresented"/> or <see cref="ValidityPeriodFormat.Enhanced"/>
        /// </summary>
        public ServiceCentreTimeStamp ServiceCentreTimeStamp { get; private set; }
        /// <summary>
        /// TP-VP
        /// </summary>
        public ValidityPeriod ValidityPeriod { get; private set; }
        /// <summary>
        /// TP-UDHI
        /// </summary>
        public UserDataHeaderIndicator UserDataHeaderIndicator { get; private set; }
        /// <summary>
        /// 
        /// </summary>
        public IDecoder DataDecoder { get; set; }
        /// <summary>
        /// TP-UDL: User data length, length of message
        /// </summary>
        public byte UserDataLength { get; private set; }
        /// <summary>
        /// 
        /// </summary>
        public IEnumerable<byte> Data { get; private set; }



        Pdu _Parse(Stream rawPdu)
        {
            rawPdu.Position = 0;

            SmscByteLength = (byte)rawPdu.ReadByte();
            if (SmscByteLength > 0)
            {
                if (SmscByteLength == 1) throw new InvalidDataException("smscByteLength = 1");
                SmscType = (byte)rawPdu.ReadByte();
                SmscNumber = rawPdu.Read(SmscByteLength - 1);
            }

            PduHeader = (PduHeader)rawPdu.ReadByte();
            switch (PduHeader.Type)
            {
                case PduType.SmsDeliver:
                    {
                        Address = OriginatingAddress.Parse(rawPdu);

                        ReadPidDcs(rawPdu);
                        //SMS-DELIVER always carries TP-SCTS (bits 3-4 of the first octet are TP-LP, not TP-VPF)
                        ServiceCentreTimeStamp = new ServiceCentreTimeStamp(rawPdu.Read(7));
                        ReadUserData(rawPdu);
                        break;
                    }
                case PduType.SmsSubmit:
                    {
                        Address = DestinationAddress.Parse(rawPdu);
                        ReadPidDcs(rawPdu);
                        switch (PduHeader.ValidityPeriodFormat)
                        {
                            case ValidityPeriodFormat.NotPresent:
                                break;
                            case ValidityPeriodFormat.PresentAndIntegerRepresented:
                                ValidityPeriod = new ValidityPeriod((byte)rawPdu.ReadByte(), this);
                                break;
                            case ValidityPeriodFormat.PresentAndSemiOctetRepresented:
                            case ValidityPeriodFormat.Enhanced:
                                //absolute (semi-octet time) or enhanced: 7 raw octets kept as-is
                                ServiceCentreTimeStamp = new ServiceCentreTimeStamp(rawPdu.Read(7));
                                break;
                        }
                        ReadUserData(rawPdu);
                        break;
                    }
                //case PduType.SmsSubmitReport:
                //    {
                //        break;
                //    }

                default: throw new NotSupportedException(PduHeader.Type.ToString());
            }
            return this;
        }

        void ReadPidDcs(Stream rawPdu)
        {
            ProtocalIdentifier = (byte)rawPdu.ReadByte();
            DataCodingScheme = (DataCodingScheme)rawPdu.ReadByte();

            switch (DataCodingScheme.CharacterSet)
            {
                case CharacterSet.GSM7Bit:
                    DataDecoder = new SevenBitEncrypt();
                    break;
                case CharacterSet.UCS2:
                    DataDecoder = new UnicodeEncrypt();
                    break;

                default://8bit data or reserved
                    break;
            }
        }

        void ReadUserData(Stream rawPdu)
        {
            //length of data after decode in byte
            //7bit => decode to byte => take DataLength - HeadSize
            //unicode/8bit => length = DataLength - HeadSize, string_unicode take 1/2 length
            this.UserDataLength = (byte)rawPdu.ReadByte();
            int udhi_length = 0;
            int data_padding = 0;
            if (PduHeader.IsUserDataHeaderIndicator)
            {
                UserDataHeaderIndicator = UserDataHeaderIndicator.Read(rawPdu);
                udhi_length = UserDataHeaderIndicator.GetData().Count();
                data_padding = UserDataHeaderIndicator.Padding;
            }
            int dataLength = DataCodingScheme.CharacterSet switch
            {
                CharacterSet.GSM7Bit => (int)Math.Ceiling(1.0 * (this.UserDataLength - udhi_length) / 8 * 7 - data_padding),//6.125 -> 7 (padding 0);  118.125 -> 118 (padding 1);
                //CharacterSet.UCS2 => this.UserDataLength - udhi_length,
                _ => this.UserDataLength - udhi_length
            };
            Data = rawPdu.Read(dataLength);
        }

        public static explicit operator byte[](Pdu pdu) => pdu.GetBytes().ToArray();

        /// <summary>
        /// PDU as uppercase hex for AT+CMGS in PDU mode (3GPP TS 27.005 3.5.1).
        /// <paramref name="tpduLength"/> is the TPDU octet count, excluding the SMSC part (length octet + address).
        /// </summary>
        internal string ToPduModeHex(out int tpduLength)
        {
            byte[] bytes = GetBytes().ToArray();
            tpduLength = bytes.Length - 1 - bytes[0];
            return BitConverter.ToString(bytes).Replace("-", string.Empty);
        }
        IEnumerable<byte> GetBytes()
        {
            yield return SmscByteLength;
            if (SmscByteLength > 0)
            {
                if (SmscNumber is null)
                    throw new InvalidDataException($"{nameof(SmscNumber)} is null but {nameof(SmscByteLength)} have value");

                if (SmscByteLength != SmscNumber.Length + 1)
                    throw new InvalidDataException($"{nameof(SmscByteLength)} wrong value");

                yield return SmscType;
                foreach (var b in SmscNumber)
                    yield return b;
            }

            yield return (byte)PduHeader;

            if (Address is null)
                throw new InvalidDataException($"{nameof(Address)} is null");
            foreach (var b in Address.GetData())
                yield return b;

            yield return ProtocalIdentifier;
            yield return (byte)DataCodingScheme;

            switch (PduHeader.Type)
            {
                case PduType.SmsDeliver:
                    //TP-SCTS is mandatory; bits 3-4 of the first octet are TP-LP here, not TP-VPF
                    if (ServiceCentreTimeStamp is null)
                        throw new InvalidDataException($"{nameof(ServiceCentreTimeStamp)} is null");
                    foreach (var b in ServiceCentreTimeStamp.GetData())
                        yield return b;
                    break;

                case PduType.SmsSubmit:
                    switch (PduHeader.ValidityPeriodFormat)
                    {
                        case ValidityPeriodFormat.NotPresent:
                            break;

                        case ValidityPeriodFormat.PresentAndIntegerRepresented:
                            if (ValidityPeriod is null)
                                throw new InvalidDataException($"{nameof(ValidityPeriod)} is null");
                            foreach (var b in ValidityPeriod.GetData())
                                yield return b;
                            break;

                        case ValidityPeriodFormat.PresentAndSemiOctetRepresented:
                        case ValidityPeriodFormat.Enhanced:
                            //7 octets (absolute time or enhanced format), stored in ServiceCentreTimeStamp
                            if (ServiceCentreTimeStamp is null)
                                throw new InvalidDataException($"{nameof(ServiceCentreTimeStamp)} is null");
                            foreach (var b in ServiceCentreTimeStamp.GetData())
                                yield return b;
                            break;
                    }
                    break;

                default:
                    throw new NotSupportedException(PduHeader.Type.ToString());
            }

            yield return UserDataLength;
            if (PduHeader.IsUserDataHeaderIndicator)
            {
                foreach (var b in (byte[])UserDataHeaderIndicator)
                    yield return b;
            }
            foreach (var b in Data)
                yield return b;
        }


        public static Pdu Parse(byte[] rawPdu)
        {
            using (var ms = new MemoryStream(rawPdu)) return Parse(ms);
        }
        public static Pdu Parse(Stream rawPdu) => new Pdu()._Parse(rawPdu);


        public static Pdu TryParse(byte[] rawPdu)
        {
            using (var ms = new MemoryStream(rawPdu)) return TryParse(ms);
        }
        public static Pdu TryParse(Stream rawPdu)
        {
            try
            {
                return new Pdu()._Parse(rawPdu);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="desNumber">
        /// +xxxx ( International )<br></br>
        /// 0xxx ( National )
        /// </param>
        /// <param name="message"></param>
        /// <param name="ValidityPeriod"></param>
        /// <returns></returns>
        public static IEnumerable<Pdu> Create(
            string desNumber, string message, TimeSpan? ValidityPeriod = null
            )
        {
            if (!ValidityPeriod.HasValue)
                ValidityPeriod = TimeSpan.Zero;

            bool isNumber = desNumber.All(x => x == '+' || (x >= '0' && x <= '9'));
            if (!isNumber)
                throw new InvalidDataException($"'{desNumber}' requied number and/or '+' only");

            bool isUnicode = message.Any(x => x > 128);

            IEncodeDecode encodeDecode = isUnicode ? UnicodeEncrypt.Instance : SevenBitEncrypt.Instance;
            Encoding encoding = isUnicode ? Encoding.Unicode : Encoding.ASCII;
            //Data max 140 bytes => 140/7*8 = 160 chars 7 bit or 140/2 = 70 char 16 bit
            int chars_length_per_msg = isUnicode ? 70 : 160;
            if (message.Length > chars_length_per_msg)//need split message
            {
                //6 bit UDHI then data 134 bytes => 134/7*8 = 153.1428 chars 7 bit or 67 char 16 bit
                chars_length_per_msg = isUnicode ? 67 : 153;
            }

            List<string> msgs = Enumerable.Range(0, (int)Math.Ceiling(message.Length * 1.0 / chars_length_per_msg))
                .Select(x => message.Substring(x * chars_length_per_msg, Math.Min(chars_length_per_msg, message.Length - x * chars_length_per_msg)))
                .ToList();
            byte CSMSReferenceNumber = (byte)new Random((int)DateTime.Now.Ticks).Next();

            for (int i = 0; i < msgs.Count; i++)
            {
                //http://www.gsm-modem.de/sms-pdu-mode.html
                //https://www.smsdeliverer.com/online-sms-pdu-encoder.aspx
                Pdu pdu = new Pdu();
                pdu.SmscByteLength = 0;//just zero
                pdu.PduHeader = new PduHeader(0x00);
                pdu.PduHeader.Type = PduType.SmsSubmit;
                pdu.PduHeader.IsStatusReportRequest = false;//if need report success or failed
                pdu.PduHeader.ValidityPeriodFormat = ValidityPeriodFormat.PresentAndIntegerRepresented;
                pdu.PduHeader.IsUserDataHeaderIndicator = msgs.Count > 1;
                pdu.Address = new DestinationAddress()
                {
                    MessageReference = 0,
                    AddressLength = (byte)desNumber.TrimStart('+').Length,
                    //If a subscriber enters a telephone number with `+' sign at its start, the `+' sign will be removed and the address gets TON=1 (international number), NPI=1.
                    //The number itself must always start with a country code and must be formatted exactly according to the E.164 standard.
                    //
                    //In contrast, for numbers written without `+' sign the address gets TON=0 (unknown), NPI=1.
                    //In this case the number must adhere to the mobile operator's dial plan,
                    //which means that international numbers must have the international prefix
                    //(00 in most countries, but 011 in the USA) before the country code and numbers for long-distance calls must start with the trunk prefix
                    //(0 in most countries, 1 in the USA) followed by a trunk code.
                    NPI = NumberingPlanIdentification.ISDNTelephoneNumberingPlan,
                    TON = desNumber.StartsWith("+") ? TypeOfNumber.InternationalNumber : TypeOfNumber.Unknown,
                    Address = desNumber.Trim('+').ToDecimalSemiOctets(),
                };
                pdu.ProtocalIdentifier = 0;
                pdu.DataCodingScheme = new DataCodingScheme(0x00);
                //pdu.DataCodingScheme.Class = MessageClass.FlashMessage;
                pdu.DataCodingScheme.CharacterSet = isUnicode ? CharacterSet.UCS2 : CharacterSet.GSM7Bit;

                pdu.ValidityPeriod = new ValidityPeriod(pdu);
                pdu.ServiceCentreTimeStamp = new ServiceCentreTimeStamp(DateTime.Now.AddHours(1));

                if (pdu.PduHeader.IsUserDataHeaderIndicator)
                {
                    pdu.UserDataHeaderIndicator = new UserDataHeaderIndicator();
                    pdu.UserDataHeaderIndicator.InformationElementIdentifier = InformationElementIdentifier.ConcatenatedShortMessages;
                    pdu.UserDataHeaderIndicator.UserData = new ConcatenatedSms8()
                    {
                        CSMSReferenceNumber = CSMSReferenceNumber,
                        TotalNumberOfParts = (byte)msgs.Count,
                        PartNumberInTheSequence = (byte)(i + 1),
                    };
                }

                //TP-UDL (3GPP TS 23.040 9.2.3.16): GSM 7-bit => septets (UDH + fill bits included), 8-bit/UCS2 => octets (UDH included)
                int udhOctets = pdu.PduHeader.IsUserDataHeaderIndicator ? pdu.UserDataHeaderIndicator.UDHLength + 1 : 0;
                if (isUnicode)
                {
                    byte[] data = encodeDecode.Encode(msgs[i]);
                    pdu.Data = data;
                    pdu.UserDataLength = (byte)(udhOctets + data.Length);
                }
                else
                {
                    //fill bits so the text starts on a septet boundary after the UDH
                    int fillBits = udhOctets == 0 ? 0 : pdu.UserDataHeaderIndicator.Padding;
                    byte[] septets = Encoding.ASCII.GetBytes(msgs[i]);
                    pdu.Data = _PackSeptets(septets, fillBits);
                    pdu.UserDataLength = (byte)((udhOctets * 8 + fillBits) / 7 + septets.Length);
                }

#if DEBUG
                //https://www.smsdeliverer.com/online-sms-pdu-encoder.aspx Validity period (hours):	 2
                //test 1
                //0011000A81 3018111111 00 00 17 17 C8329BFD064D9B5362999DB697E565B96BFC6E8700
                //test 2
                //0051000A81 3018111111 00 08 17 8C 050003000301 005200FA00740020006C007500690020002C0020006B006800F4006E006700200072006100200074006800EA006D002000731EA3006E0020007000681EA9006D0020006E00EA006E0020006300F30020007400681EDD00690020006700690061006E0020006300680061007500200063006800751ED10074002000630068006F002000621EA3
                //0051000A81 3018111111 00 08 17 8C 050003000302 006E00200074006800E2006E002C0020006E00EA006E0020006E006800EC006E0020006E006701B01EDD00690020006300F30020007400ED0020006301A1002000721ED300690020002C00200074006100790020006E00E000790020006300681EAF00630020006D1ED90074002000761EE300740020006C01690020007200751ED300690020
                //0051000A81 3018111111 00 08 17 48 050003000303 00621EC700700020006400ED0020002C0020006300F2006E0020007200751ED3006900200063006800610020006300681EAF00630020006D1ED900740020007600E3

                //tool
                //test 1
                //0011000A01 3018111111 00 00 32901112008282 17 C8329BFD064D9B5362999DB697E565B96BFC6E8700
                //test 2
                //                          time -  data length - udh - dataaaaa
                //0051000A01 3018111111 00 08 17 46 050003970301 005200FA00740020006C007500690020002C0020006B006800F4006E006700200072006100200074006800EA006D002000731EA3006E0020007000681EA9006D0020006E00EA006E0020006300F30020007400681EDD00690020006700690061006E0020006300680061007500200063006800751ED10074002000630068006F002000621EA3006E00200074
                //0051000A01 3018111111 00 08 17 46 050003100302 006800E2006E002C0020006E00EA006E0020006E006800EC006E0020006E006701B01EDD00690020006300F30020007400ED0020006301A1002000721ED300690020002C00200074006100790020006E00E000790020006300681EAF00630020006D1ED90074002000761EE300740020006C01690020007200751ED30069002000621EC700700020006400ED
                //0051000A01 3018111111 00 08 17 1B 050003100303 0020002C0020006300F2006E0020007200751ED3006900200063006800610020006300681EAF00630020006D1ED900740020007600E3
                string hex = BitConverter.ToString(pdu.GetBytes().ToArray()).Replace("-", string.Empty);
#endif
                yield return pdu;
            }
        }

        /// <summary>
        /// Pack GSM 7-bit septets, starting after <paramref name="fillBits"/> fill bits (LSB first).
        /// Output length is exactly ceil((fillBits + septets * 7) / 8) octets.
        /// </summary>
        static byte[] _PackSeptets(byte[] septets, int fillBits)
        {
            byte[] result = new byte[(fillBits + septets.Length * 7 + 7) / 8];
            int bit = fillBits;
            foreach (byte septet in septets)
            {
                int value = septet & 0x7F;
                int index = bit / 8;
                int offset = bit % 8;
                result[index] |= (byte)(value << offset);
                if (offset > 1)
                    result[index + 1] |= (byte)(value >> (8 - offset));
                bit += 7;
            }
            return result;
        }
    }
}
