# RiseOn Paint

Dev dùng `com.riseon.paint` để sơn màu, vẽ mask hoặc lau và làm lộ hình trong game Unity.

## Mục lục

- [Tổng quan](#tổng-quan)
- [Cài đặt](#cài-đặt)
- [Thành phần](#thành-phần)
- [Hướng dẫn nhanh](#hướng-dẫn-nhanh)
- [Yêu cầu](#yêu-cầu)
- [Lịch sử thay đổi](#lịch-sử-thay-đổi)
- [Giấy phép](#giấy-phép)

## Tổng quan

Mỗi surface sở hữu một texture GPU và một binding vào target. Paint xử lý nét ngoài camera, nên SpriteRenderer, uGUI và atlas mesh dùng chung API. Preset Wipe giữ phép lau theo capsule của Wipe2D. Màu generic dùng RGBA premultiplied linear.

## Cài đặt

Dev cài Odin Inspector và thêm scoped registry RiseOn với scope `com.riseon`.

```json
{
  "scopedRegistries": [{"name": "RiseOn", "url": "https://upm.riseongamestudio.com", "scopes": ["com.riseon"]}],
  "dependencies": {"com.riseon.paint": "file:../LocalPackages/Paint"}
}
```

Dependency khi cài qua registry

<!-- riseon:self-install -->
```json
{"com.riseon.paint": "1.0.0"}
```
<!-- /riseon:self-install -->

Dùng Git URL `https://github.com/riseongamestudio/Paint.git` cho cài trực tiếp từ Git. Clone nội bộ dùng `git@github-riseon:riseongamestudio/Paint.git`. Để cài từ source local, đặt checkout vào `LocalPackages/Paint` ở project root và dùng đường dẫn `file:` như ví dụ.

## Thành phần

| Component | Target |
| --- | --- |
| `PaintSurfaceSprite` | SpriteRenderer Simple, Mask, RGBA hoặc Wipe |
| `PaintSurfaceImage` | uGUI Image Simple, Mask, RGBA hoặc Wipe |
| `PaintSurfaceMesh` | Mesh tĩnh, một material slot, UV0 hoặc UV1, Mask hoặc RGBA |
| `PaintDrag` | Nét theo pointer EventSystem |
| `Wiper`, `WiperDrag` | Cọ Wipe và thao tác kéo cọ 2D |

## Hướng dẫn nhanh

Gắn surface, bấm **Setup Editor** và gán target. Gắn `PaintDrag` nếu nhận input qua EventSystem. Sprite cần Graphic hoặc Collider2D ở nguồn pointer; mesh cần PhysicsRaycaster và MeshCollider non-convex trùng mesh và transform. Cấu hình layer raycast gồm cả vật che. Mesh dùng UV không chồng, cách mép atlas ít nhất hai texel và cách chart bên cạnh ít nhất năm texel tại độ phân giải đã chọn.

Dev tự quản input mở nét bằng `BeginStroke`, nộp điểm với `PaintUV`, `PaintWorld` hoặc `PaintScreen` rồi gọi `EndStroke`. Dùng một không gian trên mỗi nét. Radius lần lượt tính bằng texel, Unity unit và pixel. Brush nhận màu linear thẳng. Đọc `Texture` và bind lại qua `OnTextureChanged`. `ResetPaint` chạy lại seed và xoá trạng thái nối nét.

### Tiến độ và khôi phục

`BeginStroke` và lệnh nộp điểm nhận dữ liệu khi trả `Ready` hoặc `ProgressUnavailable`. Dev thử lại cùng điểm khi trả `BudgetExceeded`. Kích thước thực và trạng thái hiển thị trên Inspector của surface.

Mask generic có thể đo phủ hoặc xoá bằng `MaskCoverage`. Màu RGBA dùng `ColorMatch` với màu đích hoặc texture đích. Region tuỳ chọn điều khiển trọng số và vùng tự hoàn tất. Khi GPU mất texture, pack khôi phục từ checkpoint RAM và lệnh đã gửi trong phiên nếu còn đủ dữ liệu. Nếu checkpoint bị vô hiệu do thiếu năng lực GPU hoặc vượt ngân sách, surface trở lại seed khi mất RT.

### Dùng Wipe từ Wipe2D

Gắn `PaintSurfaceSprite` hoặc `PaintSurfaceImage` trong namespace `RiseOn.Paint`, bật **Wipe Preset** và chọn **Visible** hoặc **Hidden**. Gán SpriteMask hoặc uGUI Mask nếu clip tham gia cách tính tiến độ. Gắn `Wiper`, chọn **Erase** hoặc **Reveal** rồi điền provider/danh sách target. Game gọi `IWiper.Move(world)` ở press/move và `EndMove()` ở release, hoặc dùng `WiperDrag` trên GameObject nhận pointer.

`ConfigureWipe(WipeSetup.Default, mask)` dùng cùng thông số khi tạo bằng code. Ngưỡng mặc định .85, fade .25 giây scaled, độ phân giải native, nhịp đọc .1 giây scaled và mip offset 3. Đọc `HasProgress` và `Progress`, nghe `OnProgressChanged` và `OnProgressThresholdReached`. Dùng các component và tham chiếu Paint khi tái tạo prefab Wipe2D.

## Yêu cầu

- Unity 6000.3, Odin Inspector với define `ODIN_INSPECTOR`.
- Utils 6.1.1, Serializables 3.0.1, URP 17.3.0, uGUI 2.0.0, UI/Physics/Physics2D 1.0.0.
- Dùng Universal Renderer để hiển thị mesh. Canvas và SpriteRenderer dùng được trên Renderer2D. GPU cần format UNorm render/sample/filter; đo và checkpoint dùng Async GPU Readback.
- Mesh cần Read/Write. Sprite nguồn dùng texture import thông thường. Atlas uGUI dùng sprite không xoay.

## Lịch sử thay đổi

Xem [CHANGELOG](CHANGELOG.md). Reviewer xem [Tests](Tests/README.md) và [CONTRIBUTING](https://github.com/riseongamestudio/Paint/blob/main/CONTRIBUTING.md).

## Giấy phép

[MIT](LICENSE.md).
