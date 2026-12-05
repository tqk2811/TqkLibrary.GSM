# Backlog TqkLibrary.GSM

Mục `[Cao]` xếp trước. Xem việc nặng: grep `^### \[Cao\]`.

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

### [Thấp] `GsmClient.Dispose` dispose luôn `IAtClient` do bên ngoài truyền vào

- **Vấn đề**: `GsmClient.Dispose()` gọi `atClient.Dispose()` mà không có cờ sở hữu (finalizer đã bỏ ở nhánh `fix/backlog-bugs`, phần này còn lại).
- **Vị trí**: `TqkLibrary.GSM/GsmClient.cs` hàm `Dispose(bool)`.
- **Vì sao**: người gọi muốn dùng lại `IAtClient` sau khi bỏ `GsmClient` thì bị đóng cổng. Sửa cần thêm tham số `leaveOpen`/`ownsAtClient` vào constructor (đổi API công khai) nên chờ user quyết.
- **Ngày ghi**: 2026-11-30

### [Thấp] Cache ghép SMS nhiều phần không bao giờ hết hạn

- **Vấn đề**: `pdu_cache` không có thời hạn; tin thiếu phần (mất một phần trên mạng) nằm mãi trong bộ nhớ. Phần khoá theo người gửi và chống đếm trùng phần đã sửa ở nhánh `fix/backlog-bugs`.
- **Vị trí**: `TqkLibrary.GSM.Extended/Advances/CMTMessage.cs` (`pdu_cache`).
- **Vì sao**: rò bộ nhớ chậm với process chạy dài; cần quyết thời hạn (vd 24 h) và có phát tin thiếu phần ra ngoài hay không.
- **Ngày ghi**: 2026-11-30

### [Vừa] `Pdu.Create` mã hoá 7-bit bằng ASCII chứ không theo bảng GSM 03.38

- **Vấn đề**: chọn UCS2 khi có ký tự `> 128`, còn lại lấy `Encoding.ASCII.GetBytes` làm septet. Ký tự ASCII khác mã trong bảng GSM mặc định (`@`, `$`, `_`, `[`, `]`, `{`, `}`, `\`, `~`, `^`, `|`, `` ` ``) bị gửi sai, và ký tự trong khoảng 0x80 (vd `£`, `é`) cũng không được ánh xạ.
- **Vị trí**: `TqkLibrary.GSM.PDU/Pdu.cs:254-257`, nhánh 7-bit gọi `_PackSeptets` trong `Create`.
- **Vì sao**: người nhận thấy ký tự khác với ký tự đã gửi; ký tự trong bảng mở rộng (escape 0x1B) còn chiếm 2 septet nên số ký tự mỗi phần cũng phải tính lại.
- **Ngày ghi**: 2026-12-06

### [Thấp] Giải mã nội dung 7-bit có UDH tính độ dài text bằng `UDL - số octet UDH`

- **Vấn đề**: `Message.Content` truyền `UserDataLength - UDH.GetData().Count()` làm số septet, nhưng UDL 7-bit tính bằng septet (gồm UDH + fill), số septet text đúng là `UDL - ((UDHL+1)*8 + fill)/7`. `Pdu._Parse` cũng tính số octet đọc theo công thức gần đúng tương tự.
- **Vị trí**: `TqkLibrary.GSM.PDU/Message.cs:60-63`, `TqkLibrary.GSM.PDU/Pdu.cs:124-129`.
- **Vì sao**: số septet yêu cầu lớn hơn thực tế; hiện được che nhờ `decompress` chỉ trả phần đọc được, nhưng có thể sinh thêm ký tự rác cuối tin khi bit dư đủ 7.
- **Ngày ghi**: 2026-12-06

### [Thấp] Project test không build nên CI chỉ build, không chạy test

- **Vấn đề**: `.github/workflows/test.yml` ghi rõ `TqkLibrary.GSM.Test` không biên dịch được trên master (gọi `_ParseLine` chỉ public ở DEBUG), nên CI chỉ chạy `dotnet build`.
- **Vị trí**: `.github/workflows/test.yml:22-30`, `TqkLibrary.GSM/AtClient/AtClientLoopReadLine.cs:122-125`.
- **Vì sao**: các lỗi parse ở trên không có test chặn hồi quy; nên dùng `InternalsVisibleTo` thay cho `#if DEBUG public`.
- **Ngày ghi**: 2026-11-30

### [Thấp] `DateTimeToBuffer` lấy `BaseUtcOffset`, bỏ qua giờ mùa hè

- **Vấn đề**: múi giờ ghi vào SCTS là `timeZoneInfo.BaseUtcOffset`, không phải `GetUtcOffset(dateTime)`.
- **Vị trí**: `TqkLibrary.GSM.PDU/ServiceCentreTimeStamp.cs` hàm `DateTimeToBuffer`.
- **Vì sao**: thời điểm rơi vào DST bị lệch 1 giờ khi giải mã lại. Chưa sửa vì đổi kết quả của hàm public và test round-trip hiện dựa vào `DateTime.Now`.
- **Ngày ghi**: 2026-12-06
