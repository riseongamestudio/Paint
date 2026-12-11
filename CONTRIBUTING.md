# Contributing to Paint

Authors and reviewers should read the [RiseOn process](https://github.com/riseongamestudio/upm/blob/f2dcb42dfeb35108ad7bb104513df4f76eb5b317/CONTRIBUTING.md). Tooling and CI use the same pin; the launcher verifies its digest before execution.

```text
python tools/riseon.py bootstrap
python tools/riseon.py check --all --worktree --repository riseongamestudio/Paint
python tools/riseon.py check --all --ref HEAD --repository riseongamestudio/Paint
```

Reviewers run [Tests](Tests/README.md) in a separate project and retain XML, logs and images. Consumer checks install the dry-run tarball in clean projects with and without Odin; comparison projects also install Wipe2D 2.0.2 and Outline.
