# 로컬 개발 DB

Windows에서 PostgreSQL 17을 기본 경로에 설치한 뒤 프로젝트 루트의 Setup-Database.cmd를 더블클릭합니다.
재부팅 후에도 같은 파일로 서버를 시작합니다. 기존 5432 서버와 별개로 127.0.0.1의 55432 포트만 사용합니다.

- create.sql은 company_portal이 없는 경우에만 DB를 만듭니다.
- schema.sql은 사내 메뉴, 부서, 직원, 계정, 근태, 거래처, 품목, 창고, 재고, 수발주, 명세, 제조 지시, 공지 테이블을 정의합니다.
- seed.sql은 예제 데이터를 추가합니다. 계정은 비활성 상태입니다.
- 스키마와 데이터는 한 트랜잭션으로 적용합니다. 재실행 시 기존 키의 값은 유지하고 누락된 예제 행은 다시 만듭니다. 기존 테이블 구조 변경은 별도 마이그레이션이 필요합니다.

데이터와 관리 계정 암호 파일은 %LOCALAPPDATA%\AI-Coding에 있습니다. 이 폴더를 공유하거나 Git에 추가하지 마세요.
관리 계정 portal_owner는 초기화, 계정 설정 및 점검에 사용합니다. 웹 API는 runtime.conf를 읽어 별도 계정 portal_app으로 접속합니다. API는 메뉴를 포함한 업무 데이터를 PostgreSQL에서 조회합니다.

- role.sql은 앱 전용 역할을 준비합니다. runtime.sql은 자격 증명, 계정 이력, 재고 이동, 품질 검사, 휴가 신청 등 추가 테이블과 권한을 적용합니다.
- 기본 스키마와 초기 데이터가 한 트랜잭션으로 처리된 후 앱 역할과 추가 테이블은 별도 트랜잭션으로 처리됩니다.
- 개발용 개인 폴더에는 암호가 있으므로 Git에 등록하거나 공유하지 마세요. SQL 파일에는 개발자의 실제 암호가 포함되지 않습니다.

PowerShell에서 SQL 콘솔 열기

```powershell
$env:PGPASSFILE = "$env:LOCALAPPDATA\AI-Coding\pgpass.conf"
& "$env:ProgramFiles\PostgreSQL\17\bin\psql.exe" -X -h 127.0.0.1 -p 55432 -U portal_owner -d company_portal
```

서버 종료

```powershell
& "$env:ProgramFiles\PostgreSQL\17\bin\pg_ctl.exe" stop -D "$env:LOCALAPPDATA\AI-Coding\pgdata" -m smart
```

## 백업 및 복구 점검

서버가 실행되는 동안 [Backup-Database.cmd](../Backup-Database.cmd)를 더블클릭합니다. 백업과 SHA-256 파일은 `%LOCALAPPDATA%\AI-Coding\backups`에 저장됩니다. 계정 해시와 업무 내용이 포함된 암호화되지 않은 백업입니다. 접근 권한을 제한하고 본인이 만든 파일만 복원하세요.

프로젝트 루트의 PowerShell에서 실제 백업 파일명을 지정합니다.

```powershell
$file = Read-Host 'Backup filename including .dump'
.\Database\backup.ps1 -Action Verify -Archive $file
.\Database\backup.ps1 -Action RestoreCopy -Archive $file
```

Verify는 체크섬과 테이블 목록을 검사합니다. RestoreCopy는 새 portal_restore_시각 DB에 복원합니다. 기존 company_portal과 앱의 연결 대상은 유지됩니다. 복원본은 확인 후에도 남아 있습니다.
