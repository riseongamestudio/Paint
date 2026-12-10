# Kiểm Paint

Reviewer cài Paint trong project thử và thêm `com.riseon.paint` vào `testables` của manifest. Chạy EditMode để kiểm resource và cấu hình Brush. Chạy PlayMode bằng Unity batchmode với GPU hoạt động. Ca đối chứng Wipe dùng thêm `com.riseon.wipe2d` 2.0.2; các ca Paint độc lập dùng dependency của Paint.

Ca chụp PNG dùng thêm module test `com.unity.modules.imageconversion` 1.0.0. Đặt đường dẫn đầu ra bằng `RISEON_PAINT_ARTIFACTS`. Ca Level 2 dùng hai sprite ngoài checkout tại `Resources/PaintWashArt/plate` và `Resources/PaintWashArt/dirt`.
