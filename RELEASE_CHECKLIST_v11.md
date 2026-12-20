# MouAla Care v11.0.0 — Release Verification Checklist

## 1. Automated Build & Security Gates (Windows 10/11 x64)
- [ ] Run `python MouAla_Care_v9.0\tools\validate_source.py` -> `PASS`.
- [ ] Run `1_CLICK_TEST_AND_BUILD.bat` -> `dotnet restore`, `dotnet test`, and `win-x64` single-file publish succeed.
- [ ] Commit generated `packages.lock.json` for both `MouAla_Care_v9.0` and `MouAlaCare.Tests` to enable `--locked-mode` in CI.
- [ ] Confirm `dotnet list MouAlaCare.sln package --vulnerable --include-transitive` reports zero vulnerable packages.
- [x] Update exact `xUnit` test count (`186/186`) in `README.md` and `SECURITY.md` from actual `dotnet test` output.
- [x] Set canonical GitHub repository URL (`https://github.com/alaaqady/MouAla-Care`) in `README.md`.

## 2. Functional & UI Verification
- [ ] Verify UAC elevation, Portable Mode detection, and clean exit.
- [ ] Verify Arabic (`RTL`) and English (`LTR`) layouts, including High-DPI (`125%` / `150%`) and Light/Dark themes.
- [ ] Verify **Quick Boost & Clean**, **Virtual RAM (Pagefile) Advisor**, and `Ctrl+K` launcher.
- [ ] Verify **Product Key Preflight** warning (GVLK / Edition mismatch) and `0xC004F069` guidance.
- [ ] Verify **Full HTML Report** export in Arabic (`dir="rtl"`) and English.

## 3. Release Artifacts & Rollback
- [ ] Generate SHA-256 checksums for `MouAla_Care.exe` and the release ZIP.
- [ ] Apply Authenticode code signing if a signing certificate is configured in CI.
- [ ] Keep `MouAla_Care_v10_2_0_UNIFIED_PATCH.zip` preserved as the rollback baseline.
