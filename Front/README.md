# Company Portal

Run the API with `dotnet run --project ../Back` from this directory.
In another terminal here, run `npm ci` and `npm start`.
Open http://localhost:4200. The development server forwards /api requests to port 5184.

GET /api/modules takes no parameters and returns a JSON array of category, name and description strings.
The home page filters this static catalog locally. Individual modules are still under development.

Run `npm test -- --watch=false` and `npm run build` to verify the frontend.
