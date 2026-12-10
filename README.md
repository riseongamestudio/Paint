# RiseOn Paint

Designer dùng Paint để vẽ mask hoặc màu lên SpriteRenderer Simple và Image Simple bằng nét runtime. Preset Wipe giữ cách lau hoặc làm lộ sprite từ hai trạng thái đầu độc lập với hướng cọ. Unity 6000.3, URP 17.3.0, uGUI 2.0.0 và Odin Inspector.

## Cài trong project Unity

Cài Odin Inspector và khai scoped registry `https://upm.riseongamestudio.com` với scope `com.riseon`. Dev làm việc trên source checkout thêm `"com.riseon.paint": "file:../LocalPackages/Paint"` trong `Packages/manifest.json`, với checkout tại `LocalPackages/Paint`. Manifest khai Utils 6.1.1 và Serializables 3.0.1; UPM resolve các gói này từ registry.

## Dùng preset Wipe từ Wipe2D

Thêm `PaintSurfaceSprite` hoặc `PaintSurfaceImage` trong namespace `RiseOn.Paint`, bấm **Setup Editor** để gán target, bật **Wipe Preset** và chọn **Visible** hoặc **Hidden**. Gán SpriteMask hoặc uGUI Mask nếu phép đo cần tính clip. Thêm `Wiper`, gán provider hoặc danh sách target và chọn **Erase** hay **Reveal**. Cọ kéo dùng `WiperDrag` và EventSystem của game. Game tự nhận input có thể gọi `IWiper.Move(world)` và `EndMove()`.

`ConfigureWipe(WipeSetup.Default, mask)` gán cùng cấu hình bằng code. Các mặc định là ngưỡng .85, fade .25 giây scaled, độ phân giải native, nhịp đọc .1 giây scaled và mip offset 3. Đọc `HasProgress` và `Progress`, nghe `OnProgressChanged` và `OnProgressThresholdReached`. Prefab Wipe2D cần gán lại bằng component và tham chiếu Paint.

## Vẽ chủ đích

Mở nét bằng `BeginStroke`, nộp các điểm với `PaintUV`, `PaintWorld` hoặc `PaintScreen` rồi gọi `EndStroke`. Dùng một không gian trên mỗi nét. Radius lần lượt tính bằng texel, Unity unit và pixel. Brush nhận màu linear thẳng. `PaintDrag` lấy pointer của EventSystem và nộp điểm screen. `Texture` là ảnh GPU chỉ đọc; bind lại khi nhận `OnTextureChanged`. `ResetPaint` trở lại trạng thái khởi tạo.

Reviewer xem [Tests](Tests/README.md) và [CONTRIBUTING](CONTRIBUTING.md).
