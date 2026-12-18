# Angular 개발 서버

최초 한 번 프로젝트 루트의 Start-Portal.cmd로 DB와 관리자 계정을 준비합니다. 이후 통합 서버를 Ctrl+C로 종료하고 개발 서버를 분리해 실행할 수 있습니다.

Front 폴더에서 두 터미널을 엽니다.

1. `dotnet run --project ../Back`으로 API를 5184 포트에서 실행합니다.
2. `npm ci`와 `npm start`를 실행하고 http://localhost:4200 을 엽니다. proxy.json이 /api 요청을 전달합니다.

앱은 GET /api/session으로 로그인 사용자의 login, employee, admin, pending을 조회합니다. 로그인하지 않은 경우 빈 응답을 받습니다. 초기 비밀번호 변경이 필요한 계정은 비밀번호 변경 화면으로 이동합니다. 업무별 경로는 app.routes.ts에서 필요할 때 로드합니다. GET /api/modules는 DB의 메뉴를 id, category, name, description 필드로 반환합니다.

`npm test -- --watch=false`로 단위 테스트를 실행하고 `npm run build`로 배포용 파일을 만듭니다. 실제 브라우저 테스트는 프로젝트 루트의 [실행 안내](../README.md)를 참고하세요.
