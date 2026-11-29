# Backlog TqkLibrary.GSM

Mục `[Cao]` xếp trước. Xem việc nặng: grep `^### \[Cao\]`.

### [Cao] CMGS ở PDU mode ghi byte nhị phân thay vì chuỗi hex, và độ dài tính cả SMSC

- **Vấn đề**: ở `MessageFormat.PduMode`, `dataWrite = (byte[])pdu` là byte thô của PDU rồi ghi thẳng vào stream sau dấu `> `; tham số độ dài truyền cho `AT+CMGS=` là `dataWrite.Length` (tính cả octet độ dài SMSC + số SMSC).
- **Vị trí**: `TqkLibrary.GSM.Extended/CMGS.cs:64-69`, `TqkLibrary.GSM.PDU/Pdu.cs:143-160`.
- **Vì sao**: theo 3GPP TS 27.005, PDU mode phải gửi PDU dưới dạng chuỗi hex ASCII, và `<length>` là số octet TPDU KHÔNG tính phần SMSC. Gửi byte thô (có thể chứa 0x1A/0x1B) làm modem hiểu nhầm Ctrl+Z/ESC hoặc trả `+CMS ERROR`, gửi SMS PDU (tin Unicode/tin dài) hỏng. Chính comment trong `Pdu.cs:316-325` cũng ghi PDU dạng hex.
- **Ngày ghi**: 2026-11-30

### [Vừa] Handler `OnPromptEvent` của CMGS là `async void`, ngoại lệ làm sập process

- **Vấn đề**: `Action<PromptEvent> action = async (PromptEvent promptEvent) => { using Stream stream = promptEvent.GetStream(); ... }` là lambda `async void`. `GetStream()` ném `InvalidOperationException` nếu subscriber khác đã lấy stream; `WriteAsync` có thể ném `IOException` khi rút cổng.
- **Vị trí**: `TqkLibrary.GSM.Extended/CMGS.cs:36-47`, `TqkLibrary.GSM/ConnectDataEvent.cs:29-35`.
- **Vì sao**: ngoại lệ trong `async void` chạy trên ThreadPool (`GsmClient._FirePromptEvent` dùng `ThreadPool.QueueUserWorkItem`) không ai bắt, kết thúc cả process.
- **Ngày ghi**: 2026-11-30

### [Vừa] Lệnh timeout xong, OK/ERROR đến muộn bị gán cho lệnh kế tiếp

- **Vấn đề**: `SendCommandAsync` chỉ đợi sự kiện `OK`/`ERROR` chung, không gắn với lệnh nào. Khi lệnh A timeout (`GsmCommandTimeoutException`), lock được nhả; lệnh B gửi ngay sau đó sẽ nhận `OK`/`ERROR` muộn của A và kết thúc sớm với kết quả sai (kèm cả `+XXX:` của A trong `_CommandResponses`).
- **Vị trí**: `TqkLibrary.GSM/GsmClient.cs:227-275`.
- **Vì sao**: dữ liệu trả về lệch một nhịp, khó chẩn đoán; nên xả/đồng bộ lại (vd gửi `AT` rồi đợi OK, hoặc bỏ phản hồi tới khi thấy echo lệnh mới) sau timeout.
- **Ngày ghi**: 2026-11-30

### [Vừa] Vòng đọc kẹt vĩnh viễn: đọc `+CMT` và chờ stream CONNECT/prompt không có timeout

- **Vấn đề**: (1) gặp `+CMT:` thì `await _serialPort.BaseStream.ReadToAsync(Consts.LineBreak)` không token/timeout; (2) sau khi có người lấy stream của `CONNECT`/`> ` thì `WaitStreamDisposeAsync()` đợi không giới hạn tới khi stream được dispose.
- **Vị trí**: `TqkLibrary.GSM/AtClient/AtClientLoopReadLine.cs:269-273`, `:146-149`, `:189-192`, `:207-210`.
- **Vì sao**: toàn bộ việc đọc cổng nằm trong một vòng `ReadData`; modem không gửi dòng dữ liệu, hoặc người dùng quên dispose `DataStream`, là mọi lệnh sau đều timeout.
- **Ngày ghi**: 2026-11-30

### [Vừa] Các hàm đọc stream lặp vô hạn khi `Read` trả 0 (EOF)

- **Vấn đề**: `Utils.Read(Stream,int)`, `Utils.ReadToAsync(Stream,byte[])` và `DataStream.DownloadAsync` cộng dồn số byte đọc được mà không kiểm `0`.
- **Vị trí**: `TqkLibrary.GSM/Utils.cs:59-68`, `TqkLibrary.GSM/Utils.cs:199-233`, `TqkLibrary.GSM/ConnectDataEvent.cs:191-210`.
- **Vì sao**: stream đóng (cổng bị rút, modem reset) thì vòng lặp quay 100% CPU mãi, không ném lỗi.
- **Ngày ghi**: 2026-11-30

### [Vừa] Finalizer gọi `Dispose` lên object managed khác

- **Vấn đề**: `~AtClientLoopReadLine()` gọi `Dispose(false)` nhưng `Dispose(bool)` vẫn `_serialPort.Dispose()` bất kể `disposing`; `~GsmClient()` tương tự gọi `atClient.Dispose()`.
- **Vị trí**: `TqkLibrary.GSM/AtClient/AtClientLoopReadLine.cs:33-48`, `TqkLibrary.GSM/GsmClient.cs:57-72`.
- **Vì sao**: trong finalizer không được đụng object managed khác (có thể đã finalize trước); `GsmClient` còn dispose `IAtClient` do bên ngoài truyền vào mà không có cờ sở hữu. Nên bỏ finalizer (không giữ handle unmanaged trực tiếp) và chỉ dispose khi `disposing == true`.
- **Ngày ghi**: 2026-11-30

### [Vừa] Cache ghép SMS nhiều phần không bao giờ hết hạn và khoá chỉ theo số tham chiếu

- **Vấn đề**: `pdu_cache` khoá theo `CSMSReferenceNumber` (8/16 bit), không kèm số người gửi, không có thời hạn; phần bị lặp cũng được `Add` và đếm vào `Count == TotalNumberOfParts`.
- **Vị trí**: `TqkLibrary.GSM.Extended/Advances/CMTMessage.cs:100-117`.
- **Vì sao**: tin thiếu phần nằm mãi trong bộ nhớ; hai người gửi trùng số tham chiếu bị ghép lẫn; phần lặp làm ghép thiếu nội dung.
- **Ngày ghi**: 2026-11-30

### [Thấp] Mỗi dòng nhận được đều tạo `Regex` mới, và lớp ký tự `[A-z]` bắt cả ký tự lạ

- **Vấn đề**: `new Regex(...)` hai lần trong `_ParseLine2` cho mỗi dòng; `[A-z0-9]` khớp cả `[ \ ] ^ _` và dấu huyền.
- **Vị trí**: `TqkLibrary.GSM/AtClient/AtClientLoopReadLine.cs:251`, `:259`.
- **Vì sao**: tốn CPU/GC vô ích; nên là `static readonly Regex` và dùng `[A-Za-z0-9]`.
- **Ngày ghi**: 2026-11-30

### [Thấp] CMGS không truyền `cancellationToken` cho các lệnh CMGF

- **Vấn đề**: `GsmClient.CMGF().ReadAsync()`/`WriteAsync(...)` trong CMGS gọi không token, kể cả trong `finally` khôi phục định dạng.
- **Vị trí**: `TqkLibrary.GSM.Extended/CMGS.cs:48-55`, `:108`.
- **Vì sao**: người gọi huỷ không dừng được phần chuyển định dạng (mỗi lệnh có thể đợi tới `CommandTimeout` 20 s).
- **Ngày ghi**: 2026-11-30

### [Thấp] Project test không build nên CI chỉ build, không chạy test

- **Vấn đề**: `.github/workflows/test.yml` ghi rõ `TqkLibrary.GSM.Test` không biên dịch được trên master (gọi `_ParseLine` chỉ public ở DEBUG), nên CI chỉ chạy `dotnet build`.
- **Vị trí**: `.github/workflows/test.yml:22-30`, `TqkLibrary.GSM/AtClient/AtClientLoopReadLine.cs:122-125`.
- **Vì sao**: các lỗi parse ở trên không có test chặn hồi quy; nên dùng `InternalsVisibleTo` thay cho `#if DEBUG public`.
- **Ngày ghi**: 2026-11-30
