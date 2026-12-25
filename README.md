# CoalMineVR — AR/VR Safety Training & Assessment Platform

CoalMineVR is an immersive training system for high-risk underground coal-mining operations. It
combines a mobile AR/VR application with a trainer dashboard that records every drill, scores the
trainee against DGMS-aligned competencies, and produces a downloadable PDF report.

The Android application contains three training modules and a shared dispatch console:

- **AR Equipment Inspection** — recognises printed PPE and hazard-sign images, overlays safety
  information and 3D holograms, and runs a short quiz.
- **Scenario 01 — Roof Fall, Toxic Gas & Smoke Maze** — a first-person emergency evacuation drill
  covering strata sounding, cave-in response, self-rescuer deployment, and zero-visibility
  wayfinding.
- **Scenario 02 — Controlled Blasting & Misfire Protocol** — a five-phase shotfiring drill
  covering circuit testing, sentry clearance, detonation, and misfire lockdown.

Each drill creates a unique `CMVR-...` session ID and streams telemetry to a Node.js/Express +
MongoDB backend. A React dashboard gives trainers filters, charts, a full event timeline per
session, and a server-rendered PDF report. The Unity client is offline-first: requests are queued
locally and replayed when the backend is reachable.

---

## Contents

- [Key features](#key-features)
- [System architecture](#system-architecture)
- [Technology stack](#technology-stack)
- [Repository structure](#repository-structure)
- [Prerequisites](#prerequisites)
- [Running the trainer dashboard](#running-the-trainer-dashboard)
- [Running the Unity application](#running-the-unity-application)
- [Connecting the app to the dashboard](#connecting-the-app-to-the-dashboard)
- [Using the dashboard](#using-the-dashboard)
- [Training session lifecycle](#training-session-lifecycle)
- [Documentation](#documentation)
- [Deployment](#deployment)
- [Compliance](#compliance)

---

## Key features

- End-to-end AR and VR training in a single Android app.
- Procedural tunnels with shared coal and shale textures, imported mine hardware, and runtime lighting.
- DGMS-aligned competency scoring with per-session pass marks.
- Unique session IDs, event timelines, device metadata, and outcome summaries.
- Offline-first telemetry with automatic queue replay.
- Trainer dashboard with live polling, KPI cards, charts, filters, and a session detail modal.
- Account-based dashboard access with admin-issued signup tokens and password-reset requests.
- Server-rendered PDF report for every session.
- Optional AR-marker walking mode for room-scale VR movement on a printed floor marker.

---

## System architecture

```text
Android app (Unity 6)
  Main Menu → AR Mode / Scenario 01 / Scenario 02
       │
       │ BackendSync: session start, batched events, complete/abandon
       │ local JSONL queue (offline-first)
       ▼
Express 5 API (TrainerDashboard/server.js)
       │ Mongoose 9
       ▼
MongoDB — coalminevr database (local or Atlas)
       │ REST + signed dashboard session token
       ▼
React 19 + Vite dashboard → sign-in, charts, filters, session detail, PDF
```

---

## Technology stack

| Layer | Technology |
| :--- | :--- |
| App | Unity 6 (`6000.5.10f1`), C#, Universal Render Pipeline |
| AR | AR Foundation, ARCore XR Plugin |
| VR / input | XR Interaction Toolkit, OpenXR, Unity Input System |
| Backend | Node.js 22, Express 5, Mongoose 9, PDFKit, Node `crypto` |
| Database | MongoDB (local or MongoDB Atlas), canonical database `coalminevr` |
| Dashboard | React 19, Vite 8, Tailwind CSS 4, Recharts, Axios |
| Reports | PDFKit (server-side) |
| Assets | Git LFS for large binary files |

---

## Repository structure

```text
Coal_Mine_ARVR/
├── README.md                  # This guide
├── context.md                 # Complete technical reference
├── Updated_context.md         # Feature snapshot, recent changelog, roadmap
├── docs/
│   ├── Guide.md               # Documentation index
│   ├── scenario1.md           # Scenario 01 deep dive
│   └── scenario2.md           # Scenario 02 deep dive
│
├── Assets/                    # Unity source
│   ├── ARImages/              # AR reference targets
│   ├── Prefabs/               # Reusable prefabs
│   ├── Scenes/                # MainMenu, ARMode, VRMode, BlastingMode
│   ├── Scripts/               # C# simulation, menu, and sync logic
│   ├── Settings/              # URP and image-target assets
│   ├── TextMesh Pro/          # TMP fonts and shaders
│   ├── XR/                    # ARCore / OpenXR / simulation loaders
│   └── XRI/                   # XR Interaction Toolkit settings
│
├── Packages/                  # Unity package manifest
├── ProjectSettings/           # Unity project configuration
│
└── TrainerDashboard/          # Backend + trainer dashboard
    ├── README.md              # Dashboard guide
    ├── DEPLOYMENT.md          # Atlas + Vercel walkthrough
    ├── server.js              # Express API, MongoDB models, auth, session routes
    ├── lib/pdfReport.js       # PDF report builder
    ├── scripts/               # Frontend bundling + DB migration scripts
    └── frontend/              # React + Vite dashboard
        ├── README.md
        └── src/               # Dashboard, auth screen, admin console, detail modal
```

Generated folders (`Library/`, `Temp/`, `Logs/`, `UserSettings/`, `.utmp/`, `build/`,
`node_modules/`) are not part of the source.

---

## Prerequisites

- **Unity Hub** and **Unity Editor 6000.5.10f1** with Android Build Support (SDK, NDK, OpenJDK).
- **Node.js 22** and npm.
- **MongoDB** locally, or a free MongoDB Atlas cluster.
- **Git** and **Git LFS** (`git lfs install`).

---

## Running the trainer dashboard

The dashboard has two parts: the Express backend and the React frontend. Run them in two
terminals.

### 1. Start the backend

```bash
cd TrainerDashboard
npm install
cp .env.example .env          # Windows PowerShell: Copy-Item .env.example .env
npm run dev                   # API at http://localhost:3000
```

Edit `.env` if you need a different MongoDB instance:

```env
PORT=3000
MONGODB_URI=mongodb://127.0.0.1:27017/coalminevr
MONGODB_DB=coalminevr
AUTH_SECRET=replace-with-a-long-random-secret
```

For MongoDB Atlas, use the `mongodb+srv://...` URI from the Atlas dashboard and keep the
`/coalminevr` database name in the path. `server.js` also pins the database with
`MONGODB_DB=coalminevr`, so a path-less URI cannot silently fall back to the default `test`
database. Without a local MongoDB or a configured URI, the API starts but the database routes
return a database-unavailable response.

If you are upgrading an older deployment, run `npm run migrate-db` once to copy legacy auth
documents from `test` and merge the old `sessions_test` collection into `coalminevr.sessions`
(non-destructive and idempotent).

Verify the API:

```bash
curl http://localhost:3000/health
```

### 2. Start the dashboard frontend

```bash
cd TrainerDashboard/frontend
npm install
npm run dev                   # Dashboard at http://localhost:5173
```

Open **http://localhost:5173**. During development, Vite proxies `/api` and `/health` to
`http://localhost:3000`. You will see the sign-in window before the dashboard loads; the seeded
default admin is `coalvradmin@gmail.com` / `admin#VR321` (change it for any shared deployment).

### 3. Production-style single server (optional)

```bash
cd TrainerDashboard
npm run build                 # builds the frontend and copies it to TrainerDashboard/public
npm start                     # serves dashboard + API from http://localhost:3000
```

### Dashboard scripts

| Command | Location | Purpose |
| :--- | :--- | :--- |
| `npm run dev` | `TrainerDashboard/` | Start the API with file watching |
| `npm start` | `TrainerDashboard/` | Start the API |
| `npm run build` | `TrainerDashboard/` | Build the frontend into `public/` |
| `npm run migrate-db` | `TrainerDashboard/` | Consolidate legacy `test` / `sessions_test` data into `coalminevr` (idempotent, non-destructive) |
| `npm run dev` | `TrainerDashboard/frontend/` | Start the Vite dev server |
| `npm run build` | `TrainerDashboard/frontend/` | Build the production bundle |
| `npm run lint` | `TrainerDashboard/frontend/` | Run Oxlint |
| `npm run preview` | `TrainerDashboard/frontend/` | Preview the production build |

---

## Running the Unity application

1. Open **Unity Hub → Add project from disk** and select this folder.
2. Open `Assets/Scenes/MainMenu.unity`.
3. Press **Play** for editor testing:
   - `WASD` / arrows to move
   - `Q` / `E` or mouse drag to look
   - Click or `F` to interact
   - `ESC` twice to return to the main menu.
4. For an Android device:
   - Enable USB debugging and connect the phone.
   - Open **File → Build Profiles**, select **Android**, choose the device, and click
     **Build And Run**.
   - Keep the scene order: `MainMenu`, `ARMode`, `VRMode`, `BlastingMode`.

> AR mode requires an ARCore-supported device. For camera pass-through, the URP mobile renderer
> must include the **AR Background Renderer Feature**.

---

## Connecting the app to the dashboard

1. On the main menu, open **SERVER CONFIG**.
2. Enter the backend base URL:
   - Local emulator/device on the same machine: `http://<your-LAN-IP>:3000`
   - Deployed backend: `https://<your-backend>.vercel.app`
3. Save. The value is stored in `PlayerPrefs` as `CMVR_BackendUrl`.
4. Enter a trainee ID in the trainee pill before starting a drill.

Android 9+ blocks cleartext HTTP by default; use HTTPS or a local network-security configuration
for plain-HTTP LAN testing.

---

## Using the dashboard

1. Open **http://localhost:5173** and sign in (or sign up with an access token issued from the admin
   console). See [Dashboard access and authentication](#dashboard-access-and-authentication).
2. Live sessions appear in the table and update every 5 seconds when **LIVE SYNC** is enabled.
3. Filter by mode, scenario, status, or search by session ID, trainee, device, or scenario.
4. Click a row to open the session detail modal:
   - metadata and result summary,
   - competency breakdown,
   - event timeline with severity,
   - PDF report download.
5. If the backend is unreachable, the dashboard shows realistic demo telemetry with an offline
   banner so the UI remains usable. If the API responds with zero sessions, the table shows an
   honest empty state instead of demo rows.

### Dashboard access and authentication

- **Sign in** with an email and password. Sessions are signed with `AUTH_SECRET` and expire after
  `AUTH_SESSION_HOURS` (default 168 hours / 7 days).
- **Sign up** requires a single-use access token generated by an admin from **ACCESS TOKENS** in the
  dashboard header. Tokens can grant the `admin` or `user` (trainer) role.
- **Forgot password** submits a reset request; an admin issues a one-time reset code from
  **ACCESS TOKENS → PASSWORD RESETS** (the code expires after 30 minutes).
- **Default admin** seeded on first connection: `coalvradmin@gmail.com` / `admin#VR321` (configure
  with `DEFAULT_ADMIN_EMAIL` / `DEFAULT_ADMIN_PASSWORD`; quote values containing `#` in `.env`).
- **Browser access:** dashboard read routes (`GET /api/sessions`, session detail, PDF, legacy
  results) require `Authorization: Bearer <token>` (the PDF link may also use `?token=<token>`).
  Admin routes (`/api/admin/*`) require the `admin` role. Unity telemetry ingestion routes remain
  open so existing APK builds keep uploading.

---

## Training session lifecycle

1. **Start** — the main menu calls `BackendSync.BeginSession(...)`, generates a session ID such as
   `CMVR-S01-20261211-143205-A7F3`, and displays it for about 3.5 seconds while the scene loads.
2. **During the drill** — phase changes, decisions, violations, quiz answers, and scans are
   logged as batched events.
3. **Complete or abandon** — the scenario sends the final score, competencies, timing, outcome,
   and error count. Early exits are recorded as abandoned sessions.
4. **Sync** — every request is written to `offline_queue.jsonl` before transmission and replayed
   when the backend is reachable.
5. **Review** — the dashboard and PDF report present the session.

---

## Documentation

| Document | What it covers |
| :--- | :--- |
| [`context.md`](context.md) | Complete technical context: architecture, scenes, scripts, data model, API, auth, configuration, deployment, roadmap |
| [`Updated_context.md`](Updated_context.md) | Feature snapshot, recent changelog (Dec 2026), remaining roadmap |
| [`docs/Guide.md`](docs/Guide.md) | Documentation index and suggested reading order |
| [`docs/scenario1.md`](docs/scenario1.md) | Scenario 01 — roof fall, toxic gas, and smoke-maze evacuation |
| [`docs/scenario2.md`](docs/scenario2.md) | Scenario 02 — controlled blasting and misfire protocol |
| [`TrainerDashboard/README.md`](TrainerDashboard/README.md) | Backend and dashboard guide, auth API, database model, migration, run commands |
| [`TrainerDashboard/frontend/README.md`](TrainerDashboard/frontend/README.md) | React dashboard structure, auth flow, scripts, and integration |
| [`TrainerDashboard/DEPLOYMENT.md`](TrainerDashboard/DEPLOYMENT.md) | MongoDB Atlas, Vercel, and Render deployment |

---

## Deployment

The recommended free deployment is:

1. **MongoDB Atlas M0** for the database (keep `/coalminevr` in the URI and set
   `MONGODB_DB=coalminevr`).
2. **Vercel** for the Express API (root directory `TrainerDashboard`, env `MONGODB_URI`,
   `MONGODB_DB`, `AUTH_SECRET`, and the default admin variables).
3. **Vercel** for the dashboard (root directory `TrainerDashboard/frontend`, env
   `VITE_API_URL=https://<backend>.vercel.app`).
4. Point the Unity **SERVER CONFIG** at the deployed backend URL.

The backend can also serve the dashboard and API from one Vercel project. If the deployment was
previously writing auth data to `test` or sessions to `sessions_test`, run `npm run migrate-db` once
against the same `MONGODB_URI` and redeploy. Full steps and troubleshooting are in
[`TrainerDashboard/DEPLOYMENT.md`](TrainerDashboard/DEPLOYMENT.md).

---

## Compliance

The training content follows concepts from the **Coal Mines Regulations, 2017** and DGMS guidance,
including strata testing (CMR 104), gas precautions (CMR 123–124), and explosives/misfire safety
(CMR 160–175). The project is aligned with the SIH 2022 problem statement **NC737** (Coal India
Limited) on AR/VR safety training for underground coal mines.

The simulations are training aids and do not replace statutory mine-rescue training,
site-specific procedures, or supervised operations.
