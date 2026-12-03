# MouAla Care

برنامج ويندوز محمول لدعم الصيانة وفحص النظام والشبكات لمهندسي الدعم الفني.

MouAla Care is a portable Windows desktop utility (WPF, .NET 8) for IT support work: system maintenance and repair, network and security checks, device provisioning, a security audit, and a winget app catalog. The interface supports English and Arabic, with light and dark themes.

## Requirements

- Windows 10/11 (x64)
- .NET 8 SDK to build
- Run as Administrator for repair and network tools

## Build

```
dotnet publish MouAlaCare.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Or run `MOUALA_CARE_BUILD_AND_BACKUP.bat` from the project folder.

## License

MIT, see [LICENSE](LICENSE).
