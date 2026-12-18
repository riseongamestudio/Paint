# RiseOn Paint

`com.riseon.paint` hỗ trợ tô màu, tô mặt nạ, xóa và hiện hình tại runtime trong Unity.

## Mục lục

- [Tổng quan](#tổng-quan)
- [Yêu cầu](#yêu-cầu)
- [Cài đặt](#cài-đặt)
- [Thành phần](#thành-phần)
- [Hướng dẫn nhanh](#hướng-dẫn-nhanh)
- [Lịch sử thay đổi](#lịch-sử-thay-đổi)
- [Giấy phép](#giấy-phép)

## Tổng quan

Mỗi surface sở hữu texture GPU và liên kết đích riêng. Nét vẽ được xử lý độc lập với camera, dùng chung API cho SpriteRenderer, uGUI và atlas của mesh. Preset Wipe giữ quy tắc capsule của Paint. Chế độ màu tổng quát dùng RGBA tuyến tính đã nhân alpha.

## Yêu cầu

- Unity 6000.3 và Odin Inspector 3.x với define `ODIN_INSPECTOR`.
- Module Tilemap đã khai báo giữ SpriteMask native trong Player IL2CPP Unity 6000.3 khi bật Strip Engine Code ([UUM-138419](https://issuetracker.unity3d.com/issues/19213)). Không cần đối tượng Tilemap trong scene hay thay đổi stripping.
- Mesh dùng Universal Renderer; Canvas và SpriteRenderer cũng hỗ trợ Renderer2D. GPU cần định dạng UNorm có thể render, sample và filter. Tiến độ và checkpoint dùng Async GPU Readback.
- Mesh phải bật Read/Write. Sprite nguồn dùng import texture thông thường; sprite atlas uGUI không được xoay.

| Hệ thống | Phiên bản | Cài đặt | Vai trò |
| --- | --- | --- | --- |
| `com.riseon.core` | 7.0.0 | RiseOn scoped registry | Setup Editor và Project Settings |
| `com.riseon.serialization` | 4.0.0 | RiseOn scoped registry | Tham chiếu provider, wiper và đích trong scene/prefab |
| `com.unity.render-pipelines.universal` | 17.3.0 | Unity Registry | Render sprite, UI và mesh bằng URP |
| `com.unity.ugui` | 2.0.0 | Unity Package Manager | Image, Mask và EventSystem |
| `com.unity.modules.ui` | 1.0.0 | Unity tích hợp | API Canvas |
| `com.unity.modules.physics` | 1.0.0 | Unity tích hợp | Raycast mesh, collider và vật che |
| `com.unity.modules.physics2d` | 1.0.0 | Unity tích hợp | Raycast sprite qua Collider2D |
| `com.unity.modules.tilemap` | 1.0.0 | Unity tích hợp | Giữ SpriteMask native khi IL2CPP stripping trên Unity 6000.3 |
| Odin Inspector | 3.x, `ODIN_INSPECTOR` | Sirenix hoặc Unity Asset Store | Inspector và assembly của pack |

## Cài đặt

Cài Odin Inspector rồi thêm RiseOn scoped registry với scope `com.riseon`.

```json
{
  "scopedRegistries": [{"name": "RiseOn", "url": "https://upm.riseongamestudio.com", "scopes": ["com.riseon"]}],
  "dependencies": {"com.riseon.paint": "file:../LocalPackages/Paint"}
}
```

Dependency khi dùng registry:

<!-- riseon:self-install -->
```json
{"com.riseon.paint": "2.0.0"}
```
<!-- /riseon:self-install -->

Cài trực tiếp từ Git bằng `https://github.com/riseongamestudio/Paint.git`. Clone nội bộ dùng `git@github-riseon:riseongamestudio/Paint.git`. Với nguồn local, đặt checkout tại `LocalPackages/Paint` ở gốc project rồi dùng đường dẫn `file:` bên trên.

## Thành phần

| Thành phần | Đích hỗ trợ |
| --- | --- |
| `PaintSurfaceSprite` | SpriteRenderer Simple; Mask, RGBA hoặc Wipe |
| `PaintSurfaceImage` | uGUI Image Simple; Mask, RGBA hoặc Wipe |
| `PaintSurfaceMesh` | Mesh tĩnh, một material slot, UV0 hoặc UV1; Mask hoặc RGBA |
| `PaintDrag` | Nét vẽ qua con trỏ EventSystem |
| `Wiper`, `WiperDrag` | Cọ Wipe và kéo cọ 2D |

## Hướng dẫn nhanh

Gắn surface, bấm **Setup Editor** rồi gán đích. Gắn `PaintDrag` để nhận con trỏ EventSystem. Nguồn con trỏ sprite cần Graphic hoặc Collider2D. Mesh cần PhysicsRaycaster và MeshCollider không convex khớp mesh và transform. Đưa vật che vào layer mask của raycast. UV mesh không được chồng nhau; chừa ít nhất hai texel quanh mép atlas và năm texel giữa các chart ở độ phân giải đã chọn.

Với input riêng, gọi `BeginStroke`, gửi điểm qua `PaintUV`, `PaintWorld` hoặc `PaintScreen`, rồi gọi `EndStroke`. Mỗi nét chỉ dùng một hệ tọa độ. Bán kính lần lượt tính bằng texel, đơn vị Unity hoặc pixel. Màu cọ là màu tuyến tính chưa nhân alpha. Đọc `Texture` và cập nhật liên kết qua `OnTextureChanged`. `ResetPaint` áp lại seed và xóa tính liên tục của nét.

### Tiến độ và phục hồi

`BeginStroke` và các lệnh gửi điểm nhận dữ liệu khi trả `Ready` hoặc `ProgressUnavailable`. Gửi lại đúng điểm sau `BudgetExceeded`. Inspector của surface hiển thị kích thước texture và trạng thái thực.

Mask tổng quát đo vùng phủ hoặc vùng xóa qua `MaskCoverage`. RGBA dùng `ColorMatch` với màu hoặc texture đích. Region tùy chọn điều khiển trọng số và hoàn thành tự động. Khi mất texture GPU, pack phục hồi từ checkpoint RAM và lệnh của phiên nếu lịch sử còn đủ. Nếu khả năng GPU hoặc ngân sách bộ nhớ vô hiệu hóa checkpoint, mất RT sẽ khôi phục seed.

Reset mở phiên phục hồi mới mà không chờ GPU readback. Yêu cầu đang chạy của phiên cũ giữ buffer và phần bộ nhớ đã đặt trước đến khi hoàn tất. Nếu chúng tạm chiếm hết ngân sách checkpoint, phiên mới trả `Pending`; input được nhận sau khi `OnStatusChanged` báo `Ready`, hoặc `ProgressUnavailable` nếu thực sự thiếu khả năng GPU hay ngân sách.

Tại **Project Settings > RiseOn > Paint > Advanced**, tạo và lưu giới hạn toàn project. Mặc định texture có 48 MiB; checkpoint, journal và dữ liệu readback có 24 MiB. Trang cũng báo khả năng R8, RGBA8 và `ReadPixels`.

### Dùng preset Wipe khi chuyển từ Paint

Gắn `PaintSurfaceSprite` hoặc `PaintSurfaceImage` thuộc `RiseOn.Paint`, bật **Wipe Preset** rồi chọn **Visible** hoặc **Hidden**. Gán SpriteMask hoặc uGUI Mask nếu clipping tham gia đo tiến độ. Gắn `Wiper`, chọn **Erase** hoặc **Reveal**, rồi gán provider hoặc danh sách đích. Gọi `IWiper.Move(world)` khi nhấn/di chuyển và `EndMove()` khi thả; hoặc dùng `WiperDrag` trên đối tượng nhận con trỏ.

`ConfigureWipe(WipeSetup.Default, mask)` cấu hình Wipe tại runtime. Công cụ Editor dùng `PaintAuthoring.ConfigureWipe(surface, renderer, mask, setup)` để gán đích, clip và preset trong scene hoặc prefab. `PaintAuthoring.SetProvider`, `SetTargets` và `SetWiper` ghi tham chiếu có Undo. Mặc định threshold .85, fade .25 giây scaled, độ phân giải gốc, readback mỗi .1 giây scaled và mip offset 3.

Qua `IWipeTarget`, chờ `Status is PaintStatus.Ready` và `HasProgress` trước khi mở minigame cần tiến độ. `Pending` nghĩa là đang đo baseline. `ProgressUnavailable` cho phép vẽ khi RT hợp lệ, nhưng game phải tự xử lý điều kiện kết thúc. Đăng ký `OnStatusChanged`, `OnProgressChanged` và `OnProgressThresholdReached`. Callback threshold chạy trước fade; `Completed` xuất hiện sau khi gửi bước fade cuối. `ResetPaint` khởi động lại surface đã tự tắt sau fade. Tạo lại prefab Paint bằng component và tham chiếu Paint.

`Wiper.InputStatus` báo nghẽn hoặc cấu hình sai. Wiper giữ điểm đã ánh xạ trong lúc chờ hàng đợi, thử lại điểm bị từ chối thành dab độc lập và giữ đuôi sau `EndMove()`. Buffer adapter có giới hạn; khi đầy sẽ gộp đuôi và ngắt tính liên tục. Input riêng phải giữ rồi gửi lại điểm bị từ chối với `BudgetExceeded`. Nét vượt ngân sách mỗi frame được xếp hàng và hoàn tất muộn theo thứ tự.

## Lịch sử thay đổi

Xem [CHANGELOG](CHANGELOG.md), [kiểm thử](Tests/README.md) và [hướng dẫn đóng góp](https://github.com/riseongamestudio/Paint/blob/main/CONTRIBUTING.md).

## Giấy phép

[MIT](LICENSE.md).

## Chuyển đổi và phiên bản Unity

Xem [MIGRATION](MIGRATION.md) để biết dependency Core/Serialization, danh tính asset được giữ, fixture tham chiếu đã ngừng dùng và luồng Unity 6000.3/6000.7. Checkout này chuẩn bị phiên bản 2.0.0; chưa khẳng định 2.0.0 đã phát hành.
