# Đóng góp cho Paint

Tác giả và reviewer đọc [quy trình RiseOn](https://github.com/riseongamestudio/upm/blob/f2dcb42dfeb35108ad7bb104513df4f76eb5b317/CONTRIBUTING.md). Tooling và CI dùng cùng pin; launcher kiểm digest trước khi chạy.

```text
python tools/riseon.py bootstrap
python tools/riseon.py check --all --worktree --repository riseongamestudio/Paint
python tools/riseon.py check --all --ref HEAD --repository riseongamestudio/Paint
```

Reviewer chạy [Tests](Tests/README.md) trong project riêng, lưu XML, log và ảnh. Consumer dùng tarball dry-run trong project sạch có và không có Odin; cài đồng thời Wipe2D 2.0.2 và Outline trong project đối chứng.
