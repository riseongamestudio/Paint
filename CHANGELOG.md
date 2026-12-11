# Thay đổi Paint

## [Unreleased]

- Gom lệnh vẽ, mip và readback của các surface trong một frame thành một lần submit; giữ thứ tự checkpoint/progress và scratch dùng chung.

- Tính dilation mesh một lần mỗi flush trong ngân sách raster, giữ hai dấu world 512 cùng frame với workload Sprite/UI.

- Khai báo module Tilemap để native SpriteMask không bị Unity 6000.3 loại khỏi player IL2CPP khi Strip Engine Code bật (UUM-138419).

## [1.0.0] - 2026-12-10

- Thêm surface SpriteRenderer, uGUI Image và mesh tĩnh.
- Thêm preset Wipe, cọ RGBA/mask, input theo pointer, phép đo và tự hoàn tất.
- Khôi phục texture trong phiên từ checkpoint và các lệnh đã ghi.
- Trạng thái Wipe phân biệt đang đo baseline, sẵn sàng, lỗi đo và hoàn tất fade. Reset chạy lại trên surface đã tự tắt.
- Wiper và PaintDrag giữ thứ tự đầu vào khi hàng đợi nghẽn. Điểm bị loại hoặc bị khuất tạo đoạn ngắt.
- Replay checkpoint và journal theo ngân sách từng frame. Có giới hạn bộ nhớ trong Project Settings và API authoring có Undo.
- Project Settings lưu cả Undo/Redo của hai giới hạn bộ nhớ khi trang còn mở và chờ nhập số xong trước khi ghi file asset.
