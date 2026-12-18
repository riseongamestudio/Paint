# Contributing to Paint

Authors and reviewers should read the [RiseOn process](https://github.com/riseongamestudio/upm/blob/a7d0a0a8dcaee38136a068e6699a4168cc6dea4c/CONTRIBUTING.md). Tooling and CI use the same pin; the launcher verifies its digest before execution.

```text
python tools/riseon.py bootstrap
python tools/riseon.py check --all --worktree --repository riseongamestudio/Paint
python tools/riseon.py check --all --ref HEAD --repository riseongamestudio/Paint
```

Reviewers run [Tests](Tests/README.md) in a separate project and retain XML, logs and images. Consumer checks install the dry-run tarball in clean projects with and without Odin; legacy comparison projects may use an already archived Paint 2.x fixture. Paint is retired and is not a dependency or a new installation requirement. Current Paint tests run without it.


Reconciliation and migration: see [MIGRATION](MIGRATION.md). Keep existing owner .meta GUIDs. Do not copy regenerated Sandbox GUIDs or overwrite uncommitted Settings controls. The 2.0.0 manifest is a migration candidate; release metadata does not prove publication.
