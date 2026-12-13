# MooZip 1.3.2

Windows x64용 한국어 압축 파일 관리자입니다. MooView의 회색 패널, 왼쪽 도구막대, 밝은 테마와 어두운 테마를 사용합니다.

[Windows x64 포터블 ZIP 다운로드](https://github.com/vegitaprince/MooZip/releases/download/v1.3.2/MooZip-Portable-1.3.2-x64.zip) · [모든 배포 파일](https://github.com/vegitaprince/MooZip/releases/latest)

## 실행하기

공식 ZIP 전체를 계속 사용할 폴더에 풀고 **MooZip.exe**를 실행하세요. 앱에서 압축하거나 풀 때는 인증서 등록이 필요 없습니다.

## Windows 11 첫 우클릭 메뉴

왼쪽 아래 **탐색기 메뉴 등록**을 누르세요. 등록이 끝나면 ZIP·7Z·RAR·TAR 파일 하나를 우클릭한 첫 화면에 **MooZip**이 표시됩니다. 처음 등록할 때 Windows에 오류 **0x800B0109**가 표시되면 아래 절차를 따르세요.

- **알아서 풀기**는 최상위 항목이 여러 개면 압축 파일 이름의 폴더에 모아 풉니다.
- **여기에 풀기**는 압축 파일이 있는 폴더에 풉니다. 앱에서 압축 파일을 열었을 때도 위쪽에 같은 버튼이 표시됩니다.
- **폴더를 선택하여 풀기…**는 저장 위치를 먼저 묻습니다.
- 일반 파일과 폴더는 여러 개를 선택해 **MooZip으로 압축…**을 실행할 수 있습니다.

Windows 10에서는 기존 탐색기 메뉴에 등록됩니다. 파일 연결은 앱의 **기본 앱 설정…**에서 지정하세요. 폴더를 이동하거나 제거하려면 먼저 그 폴더에서 PowerShell로 `.\MooZip.exe --unregister`를 실행하고, 새 위치에서 메뉴를 다시 등록하세요.

### Windows 11 메뉴 인증서 확인 및 등록

공식 1.3.2 ZIP의 **MooZipExplorer.cer**는 Windows 11 우클릭 메뉴 확장용 자체 서명 공개 인증서입니다. 인증서의 발급 대상과 발급자는 모두 **MooZip Explorer**입니다.

1. 압축을 푼 **MooZip** 폴더에서 PowerShell을 열고 파일의 SHA-256을 확인하세요.

   ```powershell
   Get-FileHash -Algorithm SHA256 -LiteralPath .\MooZipExplorer.cer
   ```

2. 출력된 **Hash**를 다음 값과 대조하세요. 값이 다르면 등록을 중단하고 공식 릴리스에서 ZIP을 다시 받으세요. [MooZip 1.3.1 공식 릴리스](https://github.com/vegitaprince/MooZip/releases/tag/v1.3.1)

   ```text
   BBFF0D70EEA157400ADE41B054EAFBDB6EEB96A3F1BE1DA118CC5541746D196F
   ```

3. 값이 일치하고 이 PC에서 인증서를 신뢰하기로 했다면 **MooZipExplorer.cer**를 열고 **인증서 설치 → 로컬 컴퓨터 → 모든 인증서를 다음 저장소에 저장 → 신뢰할 수 있는 사람**을 선택하세요. **로컬 컴퓨터**에 등록하려면 관리자 승인이 필요하며 인증서 신뢰는 이 PC에 적용됩니다.
4. MooZip에서 **탐색기 메뉴 등록**을 다시 누르세요. 메뉴 등록을 나중에 해제한 뒤에는 Windows의 컴퓨터 인증서 관리에서 이 인증서를 별도로 제거할 수 있습니다.

[Microsoft의 MSIX 인증서 오류 안내](https://learn.microsoft.com/en-us/windows/msix/msix-troubleshooting-guide#0x800b0109--certificate-chain-not-trusted)

## 업데이트

MooZip을 시작할 때 GitHub에서 새 버전을 확인합니다. 최신 버전을 확인한 뒤에는 최대 12시간 동안 시작 시 재확인을 건너뜁니다. 왼쪽 아래 **업데이트… → 지금 확인**은 언제든 사용할 수 있습니다.

- **다운로드 및 다시 시작**을 누르면 확인한 포터블 업데이트를 받고 현재 앱을 닫습니다. 같은 폴더에서 다른 MooZip 창을 열어 두었다면 모두 닫아 주세요.
- **자동 다운로드 후 MooZip을 닫을 때 적용**을 켜면 새 버전을 미리 받아 다음 정상 종료에 적용합니다. 이 경우 앱은 자동으로 다시 열리지 않습니다.
- GitHub의 SHA-256과 ZIP 안의 파일 목록을 검증합니다. 업데이트는 기존 폴더에서 프로그램 파일만 교체합니다. 다운로드와 작업 공간에는 쓰기 권한이 필요합니다.
- 1.2.0 이하에서 오려면 최신 포터블 ZIP을 한 번 직접 받아 기존 앱을 닫은 뒤 파일을 덮어 풀어 주세요. 같은 폴더와 기존 공식 메뉴 패키지를 사용하면 등록 경로와 인증서를 다시 설정할 필요가 없습니다.

## 사용

- 홈에 ZIP, 7Z, RAR, TAR 파일을 놓으면 내용을 볼 수 있습니다. 일반 파일이나 폴더를 놓으면 새 압축 창이 열립니다.
- 새로 압축 창에서 여러 위치의 파일과 폴더를 추가한 뒤 ZIP 또는 7Z로 저장하세요. ZIP은 압축 수준을 선택할 수 있습니다.
- 알아서 풀기는 압축 파일이 있는 위치에 풉니다. 최상위 항목이 여러 개면 압축 파일 이름의 폴더를 만듭니다. 출력할 항목과 기존 이름이 겹치면 새 항목에 번호를 붙입니다.
- 전체 풀기와 선택 풀기에서는 대상 폴더를 직접 고릅니다. 선택한 항목은 압축 안의 경로를 유지합니다.
- 암호가 걸린 파일은 열거나 풀 때 암호를 입력합니다. 새 압축 파일은 암호 없이 생성합니다.
- Ctrl+O로 열기, Ctrl+N으로 새로 압축, Ctrl+F로 검색합니다. 목록에서 Ctrl 또는 Shift를 누른 채 여러 항목을 선택할 수 있습니다.
- 최근 목록과 테마는 현재 사용자 계정의 LocalAppData 아래 MooZip 폴더에 저장합니다.

## 빌드

Windows x64에서 .NET 10 SDK, PowerShell 7, Visual Studio C++ 데스크톱 개발 도구와 Windows SDK로 `.\build.ps1`을 실행하세요. 포터블 ZIP은 artifacts/release에 생성됩니다.

공식 릴리스에서 동일한 메뉴 명령을 계속 제공할 때는 기존 공식 ZIP을 풀고 그 MooZip 폴더를 -ReuseExplorerFrom에 전달하세요. 이 옵션은 기존 등록과 서명 인증서를 이어서 사용합니다.

메뉴 패키지 빌드는 기본적으로 한 번만 사용하는 서명 키를 생성하고 공개 인증서를 배포 폴더에 넣습니다. 직접 빌드한 패키지는 공식 릴리스와 인증서가 다릅니다. 별도 서명 인증서를 사용할 때는 manifest의 Publisher와 인증서 주체가 일치해야 하며 빌드에 -CertificateThumbprint를 지정하세요. 압축 라이브러리 라이선스는 ThirdParty.txt에 있습니다.
