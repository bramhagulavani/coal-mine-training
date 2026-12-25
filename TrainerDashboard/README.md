# TrainerDashboard — Telemetry Backend & Trainer Console

`TrainerDashboard/` is the server-side half of CoalMineVR. It receives session telemetry from the
Android app, stores it in MongoDB, exposes a REST API, generates PDF reports, and serves the React
dashboard used by trainers and supervisors.

For the full project overview, see the root [`README.md`](../README.md). For deep technical
detail, see [`../context.md`](../context.md).

---

## What it does

- Creates and tracks a uniquely identified session for every drill.
- Accepts batched telemetry events during a drill.
- Persists final scores, competency rows, timing, device metadata, and outcome summaries.
- Generates a detailed per-session PDF report with PDFKit.
- Serves a filterable session list and full session detail to the dashboard.
- Keeps backwards compatibility with older APKs that submit only a final score.
- Supports an offline-first Unity client that queues requests and replays them later.

---

## Directory structure

```text
TrainerDashboard/
├── README.md                 # This file
├── DEPLOYMENT.md             # MongoDB Atlas + Vercel + Render guide
├── .env.example              # Environment template
├── .gitignore
├── package.json              # Backend scripts and dependencies
├── server.js                 # Express API, Mongoose model, session routes
├── lib/
│   └── pdfReport.js          # PDFKit report builder
├── scripts/
│   ├── build-frontend.js     # Builds frontend/dist and copies it to public/
│   └── migrate-db.js         # Consolidates legacy DB/collections into coalminevr
└── frontend/                 # React + Vite dashboard
    ├── README.md
    ├── .env.example
    ├── index.html
    ├── package.json
    ├── vite.config.js
    └── src/
        ├── main.jsx
        ├── App.jsx
        ├── auth.js
        ├── index.css
        └── components/
            ├── SessionDetailModal.jsx
            ├── AuthScreen.jsx
            └── AdminAccessModal.jsx
```

---

## Tech stack

| Layer | Technology |
| :--- | :--- |
| Runtime | Node.js 22 (CommonJS) |
| API | Express 5 |
| Database | MongoDB via Mongoose 9 |
| PDF | PDFKit |
| Middleware | `cors`, `express.json({ limit: '2mb' })`, request logger |
| Config | `dotenv` |
| Frontend | React 19, Vite 8, Tailwind CSS 4, Recharts, Axios, Lucide |

---

## Running the dashboard

### Prerequisites

- Node.js 22 and npm.
- MongoDB running locally on `127.0.0.1:27017`, or a MongoDB Atlas connection string.

### 1. Configure the backend

```bash
cd TrainerDashboard
cp .env.example .env          # Windows PowerShell: Copy-Item .env.example .env
```

Edit `.env`:

```env
PORT=3000
MONGODB_URI=mongodb://127.0.0.1:27017/coalminevr
```

For Atlas:

```env
MONGODB_URI=mongodb+srv://<user>:<password>@cluster0.xxxxx.mongodb.net/coalminevr?retryWrites=true&w=majority&maxPoolSize=5
```

### 2. Install and start the backend

```bash
npm install
npm run dev        # http://localhost:3000 (auto-reload)
# or
npm start          # http://localhost:3000
```

Verify:

```bash
curl http://localhost:3000/health
```

### 3. Install and start the dashboard frontend

Open a second terminal:

```bash
cd TrainerDashboard/frontend
npm install
npm run dev        # http://localhost:5173
```

The Vite dev server proxies `/api` and `/health` to `http://localhost:3000`.

### 4. Single-server option

```bash
cd TrainerDashboard
npm run build      # builds the frontend and copies it into public/
npm start          # dashboard + API on http://localhost:3000
```

### MongoDB without a local install

```bash
docker run -d --rm --name cmvr-mongo -p 27017:27017 mongo:7
```

---

## Environment variables

| Variable | Default | Notes |
| :--- | :--- | :--- |
| `PORT` | `3000` | Vercel sets this automatically |
| `MONGODB_URI` | `mongodb://127.0.0.1:27017/coalminevr` | Never expose this to the client. Include `/coalminevr` in the path |
| `MONGODB_DB` | `coalminevr` | Canonical database name; also enforced via the connection's `dbName` option |
| `VITE_API_URL` | `http://localhost:3000` | Frontend build-time variable |
| `AUTH_SECRET` | dev fallback | HMAC secret for signing dashboard session tokens; set a long random value |
| `AUTH_SESSION_HOURS` | `168` | Dashboard session lifetime in hours |
| `DEFAULT_ADMIN_EMAIL` | `coalvradmin@gmail.com` | Admin account seeded on first database connection |
| `DEFAULT_ADMIN_PASSWORD` | `admin#VR321` | Default admin password (quote values containing `#`) |

The Unity app stores only the API base URL in `PlayerPrefs["CMVR_BackendUrl"]`. The MongoDB URI
stays on the server.

---

## API overview

| Method | Path | Purpose |
| :--- | :--- | :--- |
| `GET` | `/health` | Service status, database state, uptime |
| `POST` | `/api/auth/signup` | Create account using a single-use admin-issued access token |
| `POST` | `/api/auth/login` | Sign in and receive a signed session token |
| `GET` | `/api/auth/me` | Current signed-in user |
| `POST` | `/api/auth/forgot-password` | Submit a password reset request for admins |
| `POST` | `/api/auth/reset-password` | Set a new password with an admin-issued reset code |
| `GET` | `/api/admin/users` | List users (admin only) |
| `GET` / `POST` | `/api/admin/tokens` | List / generate single-use access tokens (admin only) |
| `DELETE` | `/api/admin/tokens/:tokenId` | Revoke an access token (admin only) |
| `GET` | `/api/admin/password-resets` | List password reset requests (admin only) |
| `POST` | `/api/admin/password-resets/:id/code` | Issue a one-time reset code (admin only) |
| `POST` | `/api/training-sessions` | Create/complete a `CMVR-TRAINING-...` parent session (idempotent, open ingestion) |
| `POST` | `/api/sessions/start` | Create or reuse an `in_progress` session |
| `POST` | `/api/sessions/:sessionId/events` | Append a deduplicated event batch |
| `POST` | `/api/sessions/:sessionId/complete` | Upsert the final result and competencies |
| `POST` | `/api/sessions/:sessionId/abandon` | Mark an early exit |
| `GET` | `/api/sessions` | Paginated, filterable session list |
| `GET` | `/api/sessions/:sessionId` | Full session detail |
| `GET` | `/api/sessions/:sessionId/report.pdf` | Download the PDF report |
| `POST` | `/api/sessions` | Legacy score-only ingestion |
| `GET` | `/api/dashboard/results` | Legacy flat results array |

`GET /api/sessions`, `GET /api/sessions/:sessionId`, `GET /api/sessions/:sessionId/report.pdf`, and
`GET /api/dashboard/results` require a dashboard session token (`Authorization: Bearer <token>` or
`?token=<token>` for the PDF link). A missing or expired token returns `401`. Unity ingestion routes
(`POST /api/training-sessions`, `POST /api/sessions/start`, `events`, `complete`, `abandon`, and the
legacy `POST /api/sessions`) remain open so existing VR/AR builds keep working.

`GET /api/sessions` accepts `page`, `limit` (max 200), `traineeId`, `mode`, `scenario`, `status`,
`from`, `to`, and `search`.

### Dashboard authentication

- The React app shows a sign-in / sign-up window before the dashboard loads.
- **Default admin:** `coalvradmin@gmail.com` / `admin#VR321` (seeded automatically when the server
  first connects to MongoDB).
- **Sign-up requires an access token.** An admin clicks **ACCESS TOKENS** in the dashboard header
  and generates a single-use token (choose `Admin` to let the invitee create an admin account, or
  `Trainer` for read-only access). The token looks like `CMVR-XXXXXX-XXXXXX-XXXXXX-XXXXXX`.
- **Forgot password:** the user submits a reset request from the sign-in window. An admin opens
  **ACCESS TOKENS → PASSWORD RESETS**, generates a reset code, and shares it with the user. The
  code expires after 30 minutes and invalidates existing sessions when used.
- **Roles:** `admin` accounts can manage users, tokens, and reset requests via `/api/admin/*`;
  `user` (trainer) accounts can view sessions and download reports. Both roles must sign in.
- Dashboard sessions are signed tokens stored in `localStorage` (`cmvr_auth_token` /
  `cmvr_auth_user`) and expire after `AUTH_SESSION_HOURS` (default 7 days). Signing out clears them;
  a `401` from the API also returns the app to the sign-in screen.

### Quick smoke test

Ingestion routes need no auth. Capture the token from sign-in before calling dashboard read routes:

```bash
curl -X POST http://localhost:3000/api/sessions/start \
  -H "Content-Type: application/json" \
  -d '{"sessionId":"CMVR-S01-20261211-143205-A7F3","traineeId":"EMP-1042","mode":"VR","scenario":"S01_ROOF_GAS_SMOKE","passMark":0.75}'

curl -X POST http://localhost:3000/api/sessions/CMVR-S01-20261211-143205-A7F3/complete \
  -H "Content-Type: application/json" \
  -d '{"score":3,"totalAnswered":4,"passMark":0.75,"outcomeSummary":"Evacuated successfully."}'

# Sign in (jq optional; copy the token manually otherwise)
TOKEN=$(curl -s -X POST http://localhost:3000/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"coalvradmin@gmail.com","password":"admin#VR321"}' | jq -r .token)

curl -H "Authorization: Bearer $TOKEN" http://localhost:3000/api/sessions

curl -o report.pdf \
  "http://localhost:3000/api/sessions/CMVR-S01-20261211-143205-A7F3/report.pdf?token=$TOKEN"
```

---

## Database model

All application data lives in the single **`coalminevr`** database. `server.js` pins this via
`MONGODB_DB` / `dbName`, so an Atlas URI without a database path can no longer silently fall back to
the driver's default `test` database.

| Collection | Purpose |
| :--- | :--- |
| `sessions` | All drill sessions, training-session parents and their attempts |
| `users` | Dashboard accounts (hashed passwords, roles) |
| `access_tokens` | Admin-issued single-use signup tokens (stored hashed) |
| `password_resets` | Forgot-password requests and one-time reset codes (stored hashed) |

The `sessions` collection stores:

- **Identity:** `sessionId` (unique), `traineeId`, `mode`, `scenario`, `scenarioTitle`.
- **Status:** `status` (`in_progress`, `completed`, `abandoned`), `passed`, `legacy`.
- **Result:** `score`, `totalAnswered`, `percentage`, `passMark`, `errorCount`,
  `outcomeSummary`.
- **Timing:** `startedAt`, `completedAt`, `durationSeconds`, `timestamp`.
- **Deployment:** `deviceModel`, `deviceOs`, `appVersion`, `controlMode`.
- **Assessment:** `competencies[]` and `events[]`.
- **Training links:** `trainingSession` (parent flag) and `trainingSessionId` (attempt → parent).

Indexes cover `sessionId` (unique, sparse), `timestamp`, `{ traineeId, timestamp }`,
`{ scenario, timestamp }`, `{ status, timestamp }`, and `{ trainingSessionId, startedAt }`.

### Migrating older databases

If an earlier deployment wrote auth data to `test` (missing database path in `MONGODB_URI`) or
session data to the legacy `sessions_test` collection, run:

```bash
npm run migrate-db
```

The script is idempotent and non-destructive: it copies auth collections from `test` into
`coalminevr` and merges every document from `sessions_test` into `sessions` (keyed by `sessionId`),
backfilling only missing fields. Legacy collections are left untouched as a backup.

---

## Dashboard behaviour

- `API_BASE_URL` comes from `VITE_API_URL` and defaults to `http://localhost:3000`.
- Before the dashboard loads, the app shows the sign-in window (or verifies the stored token with
  `GET /api/auth/me`). All data requests use the bearer token; a `401` signs the user out.
- The frontend calls `GET /api/sessions?limit=250` (training attempts nested under their parent
  session) and falls back to the legacy `GET /api/dashboard/results` only if the primary route
  fails with a non-401 error.
- If MongoDB contains zero sessions, the table shows an honest empty state (`No training sessions
  recorded yet`). Demo sessions with an offline banner are used only when the backend is
  unreachable.
- **Live sync** polls every 5 seconds; manual refresh is always available.
- The session detail modal loads the full record and links to the PDF report (token passed with the
  URL because a download link cannot send the Axios header).
- Pass marks are per session, so Scenario 01/02 (75%) and the legacy AR score path (70%) are
  displayed correctly.
- Admins can open **ACCESS TOKENS** in the header to manage users, access tokens, and password
  resets; trainer (`user`) accounts do not see that admin console.

---

## Scripts

| Command | Purpose |
| :--- | :--- |
| `npm start` | Start the API |
| `npm run dev` | Start the API with `node --watch` |
| `npm run build` | Build the frontend and copy it into `public/` |
| `npm run migrate-db` | Consolidate legacy `test`/`sessions_test` data into the canonical `coalminevr` database |

Frontend scripts are documented in [`frontend/README.md`](frontend/README.md).

---

## Deployment

The backend is ready for Vercel's zero-configuration Express support:

- `server.js` exports the app with `module.exports = app`.
- `startServer()` listens only when the file is run directly, so Render/Railway still work.
- `connectDb()` caches the Mongoose connection between warm serverless invocations.
- `/health` stays reachable when the database is down.
- PDF responses are buffered before sending.

Step-by-step instructions for MongoDB Atlas, Vercel (single- and two-project layouts), the Render
alternative, and troubleshooting are in [`DEPLOYMENT.md`](DEPLOYMENT.md).

---

## Operational notes

- `POST /api/auth/*` and admin routes are implemented in `server.js` with Node's built-in `crypto`
  (`scrypt` passwords, HMAC-SHA256 session tokens, SHA-256 hashes for access/reset tokens) — no
  extra npm packages.
- Dashboard read endpoints require authentication and admin routes require the `admin` role.
  Unity telemetry ingestion endpoints remain open for VR/AR clients; restrict CORS and add a device
  API key before exposing the backend outside a trusted training deployment. Change the default admin
  password and set a strong `AUTH_SECRET` for production. Rotating `AUTH_SECRET` invalidates all
  active dashboard sessions.
- The default admin (`DEFAULT_ADMIN_EMAIL` / `DEFAULT_ADMIN_PASSWORD`) is seeded on every successful
  connection if missing; an existing account with that email is promoted to `admin`.
- If the dashboard shows 0 sessions while records exist in Atlas, verify `MONGODB_URI` includes
  `/coalminevr` and run `npm run migrate-db` to move any legacy `sessions_test` / `test` data into the
  canonical collections.
- Keep `maxPoolSize` small (for example 5) on Atlas M0.
- Events are capped at 1000 per session and 200 per request.
- There is no delete/reset or CSV export endpoint yet; archive or rotate sessions periodically.
