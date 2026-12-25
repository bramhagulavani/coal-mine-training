# Deploying the CoalMineVR Backend & Dashboard

This guide takes the project from local development to a free public deployment:

- **MongoDB Atlas** (M0 free cluster) for the database
- **Vercel** for the Express API (`TrainerDashboard/`)
- **Vercel** for the React dashboard (`TrainerDashboard/frontend/`)
- **Unity** pointed at the deployed API URL

There are two supported layouts:

| Layout | URLs | Use when |
| :--- | :--- | :--- |
| **Single project** (section 0) | one `https://app.vercel.app` for dashboard + API | you want one permanent link for Unity and the trainers |
| **Two projects** (sections 3–4) | `https://api.vercel.app` + `https://dashboard.vercel.app` | you want independent redeploys of each half |

The repository is already structured for Vercel's zero-configuration Express support — no extra
adapter files or rewrite rules are needed:

| Detail | How the repo handles it |
| :--- | :--- |
| Serverless entrypoint | `TrainerDashboard/server.js` exports the app with `module.exports = app` |
| Local / Render runtime | `startServer()` only runs when `server.js` is executed directly |
| Database connection | `connectDb()` caches the Mongoose connection between invocations |
| Local env template | `TrainerDashboard/.env.example` |
| Frontend env template | `TrainerDashboard/frontend/.env.example` |

---

## 0. Single-project deployment (one URL for dashboard + API)

This is the simplest option and the one recommended for the Unity app: the dashboard is
served from Vercel's CDN at `/`, and every API route stays on the Express function at
`/api/*`. There is only one permanent URL to configure in Unity.

How it works:

- `npm run build` (in `TrainerDashboard/`) builds the Vite dashboard and copies
  `frontend/dist` into `TrainerDashboard/public/`.
- Vercel serves `public/**` as static files and sends every other request to
  `TrainerDashboard/server.js`, which exports the Express app.
- `VITE_API_URL=/` makes the dashboard call the same origin, so no CORS or second URL
  is involved.

### Steps

1. Push the repository to GitHub.
2. Vercel → **Add New → Project** → import the repository.
3. Configure:
   - **Project Name:** `coalminevr-app`
   - **Root Directory:** `TrainerDashboard`
   - **Framework Preset:** `Express`
   - **Build Command:** `npm run build`
   - **Output Directory:** leave empty
4. **Environment Variables** (Production, Preview, Development):

   | Name | Value |
   | :--- | :--- |
   | `MONGODB_URI` | your Atlas connection string with `/coalminevr` in the path |
   | `MONGODB_DB` | `coalminevr` |
   | `AUTH_SECRET` | a long random secret (signs dashboard session tokens) |
   | `AUTH_SESSION_HOURS` | optional; default `168` (7 days) |
   | `DEFAULT_ADMIN_EMAIL` | optional; default `coalvradmin@gmail.com` |
   | `DEFAULT_ADMIN_PASSWORD` | optional; default `admin#VR321` (change for shared deployments) |
   | `VITE_API_URL` | `/` |

   `VITE_API_URL=/` is baked in at build time and resolves to same-origin requests. Do not
   add `PORT`. Keep `/coalminevr` in `MONGODB_URI` even though `MONGODB_DB` is set — both enforce
   the same canonical database.
5. **Deploy**.

### Verify

```bash
curl -I https://your-app.vercel.app/           # 200, text/html
curl    https://your-app.vercel.app/health     # database: "connected"

# Dashboard read routes require a signed-in session token
curl -X POST https://your-app.vercel.app/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"coalvradmin@gmail.com","password":"admin#VR321"}'
# Copy "token" from the response, then:
# curl -H "Authorization: Bearer <token>" https://your-app.vercel.app/api/sessions
```

Open `https://your-app.vercel.app/` in a browser: sign in with the admin account (or an account
created with an admin-issued access token), then confirm the dashboard shows live sessions.
Unity then uses that same URL in **SERVER CONFIG** (Unity ingestion routes stay open).

> Local development is unchanged: run `npm start` in `TrainerDashboard/` (API on :3000)
> and `npm run dev` in `TrainerDashboard/frontend/` (dashboard on :5173, proxied to :3000).
> `public/` is generated and git-ignored.

---


## 1. Create the MongoDB Atlas cluster

1. Sign in at <https://cloud.mongodb.com> and create a **free M0** cluster (region closest to your users, e.g. Mumbai `ap-south-1`).
2. **Database Access → Add New Database User**
   - Username: `coalminevr_app`
   - Password: generate a strong one and store it safely.
   - Role: **Read and write to any database** (or scope it to `coalminevr`).
3. **Network Access → Add IP Address → Allow access from anywhere** (`0.0.0.0/0`).
   - Vercel's serverless egress IPs change, so an IP allowlist cannot be used on the free plan.
   - This is acceptable for a training/demo project as long as the DB user is dedicated and limited. Never use your Atlas admin account.
4. **Connect → Drivers → Node.js** and copy the connection string:

   ```text
   mongodb+srv://coalminevr_app:PASSWORD@cluster0.xxxxx.mongodb.net/coalminevr?retryWrites=true&w=majority&maxPoolSize=5
   ```

   - Replace `PASSWORD` with the real password, URL-encoded (`@` → `%40`, `:` → `%3A`, `/` → `%2F`, `#` → `%23`).
   - Keep the database name `coalminevr` — never deploy with a path-less URI.
   - Keep `maxPoolSize=5` so warm serverless instances do not exhaust the M0 connection limit.
   - Set `MONGODB_DB=coalminevr` as well; `server.js` passes it as `dbName` to Mongoose.
   - If you are upgrading an older cluster that wrote auth data to `test` or sessions to
     `sessions_test`, run the migration once (section 2) before testing the dashboard.

---

## 2. Run locally against Atlas

```bash
cd TrainerDashboard
cp .env.example .env
# edit .env and paste the Atlas URI
npm install
npm start
```

`TrainerDashboard/.gitignore` already excludes `.env`. Verify:

```bash
curl http://localhost:3000/health
# {"status":"ok", ..., "database":"connected", ...}
```

If this cluster previously used a URI without `/coalminevr`, run the idempotent consolidation
once. It copies auth collections from `test` into `coalminevr`, merges `sessions_test` documents
into `coalminevr.sessions` (keyed by `sessionId`, backfilling only missing fields), creates the
standard indexes, and leaves all source collections untouched:

```bash
npm run migrate-db
```

On first successful connection the default admin (`coalvradmin@gmail.com` / `admin#VR321`, or
`DEFAULT_ADMIN_EMAIL` / `DEFAULT_ADMIN_PASSWORD` from `.env`) is seeded into `coalminevr.users`.
Always set a strong `AUTH_SECRET` for deployed environments; optionally set `AUTH_SESSION_HOURS`.

> `server.js` also works with a local MongoDB and no `.env` at all — it falls back to
> `mongodb://127.0.0.1:27017/coalminevr` and `MONGODB_DB=coalminevr`.

---

## 3. Deploy the backend to Vercel

1. Push the repository to GitHub.
2. In Vercel: **Add New → Project → Import** the repository.
3. Configure the project:
   - **Project Name:** `coalminevr-api` (or similar)
   - **Root Directory:** `TrainerDashboard`
   - **Framework Preset:** leave the auto-detected value (`Express` or `Other`)
   - **Build Command:** leave empty (Vercel detects the Express app)
   - **Output Directory:** leave empty
   - **Install Command:** `npm install` (default)
4. **Environment Variables** → add for **Production, Preview, and Development**:

   | Name | Value |
   | :--- | :--- |
   | `MONGODB_URI` | your Atlas connection string with `/coalminevr` in the path |
   | `MONGODB_DB` | `coalminevr` |
   | `AUTH_SECRET` | a long random secret (signs dashboard session tokens) |
   | `AUTH_SESSION_HOURS` | optional; default `168` |
   | `DEFAULT_ADMIN_EMAIL` | optional; default `coalvradmin@gmail.com` |
   | `DEFAULT_ADMIN_PASSWORD` | optional; default `admin#VR321` (recommended to override) |

   Do not add `PORT`; Vercel manages it.
5. **Deploy**.

### How the Vercel setup works

- Vercel detects `TrainerDashboard/server.js` as the Express entrypoint because it exports the app with `module.exports = app`. All requests (`/health`, `/api/...`, PDF downloads) are routed to it automatically.
- `server.js` caches the Mongoose connection in a module-level promise (`connectDb()`) and awaits it in middleware, so warm invocations reuse one connection and cold starts connect once.
- `startServer()` only runs when `server.js` is executed directly (`require.main === module`), which keeps local/Render/Railway behaviour unchanged.
- `/health` stays reachable even if MongoDB is down, and attempts a 5-second connection warm-up.
- PDF responses are buffered before sending, which avoids truncated streams on serverless.

### Verify the deployment

```bash
curl https://your-backend.vercel.app/health

# Sign in to obtain a dashboard token, then read sessions (header or ?token=)
curl -X POST https://your-backend.vercel.app/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"coalvradmin@gmail.com","password":"admin#VR321"}'
# curl -H "Authorization: Bearer <token>" https://your-backend.vercel.app/api/sessions
# curl -o report.pdf "https://your-backend.vercel.app/api/sessions/<sessionId>/report.pdf?token=<token>"
```

Expected: health returns `database: "connected"`; login returns `token` and the admin user; the
authenticated `/api/sessions` request returns `{ success: true, ... }`; and the PDF downloads with
a real file size. Without a token, `/api/sessions` returns `401 Authentication required` (that is
expected, not a deployment failure).

### Vercel notes

- **Cold starts:** the first request after idle can take a few seconds while the function boots and connects to Atlas.
- **Region:** match the function region to the Atlas region (Project → Settings → Functions → Region) to reduce latency.
- **PDF generation** is buffered into memory before sending, which avoids truncated streamed responses on serverless.
- **Connection pooling:** the cached connection uses the URI's `maxPoolSize`. Keep it small (5) on M0.
- **Timeouts:** PDF generation is fast, but if you add large reports, check the current Vercel function duration limit for your plan.
- **Hobby plan:** intended for personal/non-commercial projects. Review Vercel's terms for a commercial training deployment.

---

## 4. Deploy the dashboard to Vercel

Create a **second** Vercel project from the same repository.

1. **Add New → Project → Import** the same repo.
2. Configure:
   - **Project Name:** `coalminevr-dashboard`
   - **Root Directory:** `TrainerDashboard/frontend`
   - **Framework Preset:** `Vite`
   - **Build Command:** `npm run build`
   - **Output Directory:** `dist`
3. **Environment Variables**:

   | Name | Value |
   | :--- | :--- |
   | `VITE_API_URL` | `https://your-backend.vercel.app` (no trailing slash) |

4. **Deploy**.

`VITE_API_URL` is baked in at build time. If the backend URL changes, update the variable and redeploy the frontend.

For local development, create `TrainerDashboard/frontend/.env.local`:

```env
VITE_API_URL=http://localhost:3000
```

If it is unset, the dashboard defaults to `http://localhost:3000`. The Vite dev proxy in `vite.config.js` only applies to `npm run dev`.

---

## 5. Point Unity at the deployed API

This is the **API URL**, never the MongoDB URI.

### Option A — On the device (no rebuild)

1. Open the app's **SERVER CONFIG** panel.
2. Enter `https://your-backend.vercel.app`.
3. Save. The value is stored in `PlayerPrefs` as `CMVR_BackendUrl` and queued uploads retry immediately.

### Option B — Change defaults before building

- `Assets/Scripts/BackendSync.cs`:
  ```csharp
  public string backendUrl = "https://your-backend.vercel.app/api/sessions";
  ```
- `Assets/Scripts/MainMenuController.cs`:
  ```csharp
  public string defaultBackendUrl = "https://your-backend.vercel.app";
  ```

`BackendSync` strips a trailing `/api/sessions`, so both forms are accepted.

### Local device testing

Use your PC's LAN IP instead of `localhost`, e.g. `http://192.168.1.50:3000`. Android 9+ blocks cleartext HTTP by default; HTTPS on Vercel avoids that. For plain-HTTP LAN testing you would need an Android network-security config.

---

## 6. Alternative: Render free web service

If the serverless model is inconvenient, the backend runs unchanged on **Render**:

- **Root Directory:** `TrainerDashboard`
- **Build Command:** `npm install`
- **Start Command:** `npm start`
- **Environment Variables:** `MONGODB_URI` (with `/coalminevr`), `MONGODB_DB=coalminevr`,
  `AUTH_SECRET`, optional `AUTH_SESSION_HOURS` / `DEFAULT_ADMIN_EMAIL` / `DEFAULT_ADMIN_PASSWORD`

No adapter files or rewrite rules are needed; `server.js` still listens normally. Free instances sleep when idle, so the first request after inactivity is slow.

---

## 7. Troubleshooting

| Symptom | Likely cause | Fix |
| :--- | :--- | :--- |
| `500 FUNCTION_INVOCATION_FAILED` on every URL | The function crashed at boot, almost always because `MONGODB_URI` was missing or wrong when it started | Add the variable under **Settings → Environment Variables**, then **Redeploy** (new env vars only apply to new deployments). The server now stays alive without the DB, so `/health` should report `disconnected` instead of a 500 |
| Single-project root returns JSON instead of the dashboard | `public/` was not generated | Build Command must be `npm run build`; the build log should end with "Dashboard bundled into public/" |
| Single-project dashboard says OFFLINE / demo | `VITE_API_URL` is not `/` | Set `VITE_API_URL=/` and redeploy (it is baked in at build time) |
| `/health` returns `database: "disconnected"` | Wrong URI, unencoded password, or Atlas network access | Re-check `MONGODB_URI` (must include `/coalminevr`), URL-encode the password, allow `0.0.0.0/0` |
| Data routes return `503 Database unavailable` | MongoDB connection failed during the request | Check Vercel function logs; verify Atlas user role and URI |
| Dashboard shows 0 sessions though Atlas contains records | URI path was missing so Mongoose used `test`, or data is still in legacy `sessions_test` | Keep `/coalminevr` in `MONGODB_URI`, set `MONGODB_DB=coalminevr`, run `npm run migrate-db` against that same URI, then reload |
| Admin login fails after upgrading | Admin row still exists only in the old `test.users` collection | Run `npm run migrate-db` with the deployment's `MONGODB_URI`; confirm `coalminevr.users` has the admin |
| `/api/sessions` returns `401 Authentication required` | Dashboard read routes are protected | Sign in first; send `Authorization: Bearer <token>` or add `?token=<token>` for PDF downloads |
| Dashboard returns to sign-in immediately | Token expired, `AUTH_SECRET` rotated, or account password was reset | Sign in again; keep `AUTH_SECRET` stable across deployments |
| Dashboard opens but shows demo data / API offline | `VITE_API_URL` missing or pointing at `localhost` | Set the backend URL in Vercel and redeploy the frontend |
| CORS error in the browser | Backend unreachable or a proxy stripping headers | Verify `cors()` is enabled and call the backend URL directly |
| PDF downloads empty | Streaming issue (older deployment) | This repo buffers PDFs; redeploy the latest backend |
| Unity uploads fail | Wrong API URL or HTTP blocked | Use the HTTPS Vercel URL in SERVER CONFIG |
| Atlas connection errors under load | Pool too large for M0 | Keep `maxPoolSize=5` in the URI |

---

## 8. Deployment checklist

- [ ] Atlas M0 cluster created
- [ ] Dedicated DB user with read/write access
- [ ] Network access `0.0.0.0/0`
- [ ] `TrainerDashboard/.env` contains the Atlas URI with `/coalminevr` (local only, never committed)
- [ ] `npm run migrate-db` run once if upgrading from a `test` / `sessions_test` deployment
- [ ] Backend Vercel project: Root `TrainerDashboard`, env `MONGODB_URI`, `MONGODB_DB=coalminevr`, `AUTH_SECRET`, optional default-admin overrides
- [ ] `https://backend.vercel.app/health` shows `database: "connected"`
- [ ] Dashboard sign-in works and existing sessions are visible after login
- [ ] Default admin password changed (or `DEFAULT_ADMIN_PASSWORD` overridden) before sharing access
- [ ] Frontend Vercel project: Root `TrainerDashboard/frontend`, env `VITE_API_URL`
- [ ] Dashboard loads real sessions and downloads a PDF
- [ ] Unity SERVER CONFIG points at the backend
- [ ] One real drill appears in the dashboard with its session ID and PDF
