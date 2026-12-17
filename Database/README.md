# 로컬 개발 DB

Windows에서 PostgreSQL 17을 기본 경로에 설치한 뒤 프로젝트 루트의 Setup-Database.cmd를 더블클릭합니다.
재부팅 후에도 같은 파일로 서버를 시작합니다. 기존 5432 서버와 별개로 127.0.0.1의 55432 포트만 사용합니다.

- create.sql은 company_portal이 없는 경우에만 DB를 만듭니다.
- schema.sql은 사내 메뉴, 부서, 직원, 계정, 근태, 거래처, 품목, 창고, 재고, 수발주, 명세, 제조 지시, 공지 테이블을 정의합니다.
- seed.sql은 예제 데이터를 추가합니다. 계정은 비활성 상태입니다.
- 스키마와 데이터는 한 트랜잭션으로 적용합니다. 재실행 시 기존 키의 값은 유지하고 누락된 예제 행은 다시 만듭니다. 기존 테이블 구조 변경은 별도 마이그레이션이 필요합니다.

데이터와 관리 계정 암호 파일은 %LOCALAPPDATA%\AI-Coding에 있습니다. 이 폴더를 공유하거나 Git에 추가하지 마세요.
관리 계정은 로컬 초기화 및 점검 전용입니다. 웹 API는 현재 정적 메뉴를 사용합니다.

PowerShell에서 SQL 콘솔 열기

```powershell
$env:PGPASSFILE = "$env:LOCALAPPDATA\AI-Coding\pgpass.conf"
& "$env:ProgramFiles\PostgreSQL\17\bin\psql.exe" -X -h 127.0.0.1 -p 55432 -U portal_owner -d company_portal
```

서버 종료

```powershell
& "$env:ProgramFiles\PostgreSQL\17\bin\pg_ctl.exe" stop -D "$env:LOCALAPPDATA\AI-Coding\pgdata" -m smart
```
