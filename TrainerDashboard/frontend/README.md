# Trainer Dashboard — Frontend

This is the React single-page application that trainers use to review CoalMineVR training
sessions. It talks to the Express API in `TrainerDashboard/` and renders KPI cards, score charts,
filters, a live session table, a session detail modal, and PDF report links.

For the backend and API, see [`../README.md`](../README.md). For the full project, see the root
[`README.md`](../../README.md).

---

## Tech stack

| Layer | Technology |
| :--- | :--- |
| Framework | React 19 |
| Build tool | Vite 8 |
| Styling | Tailwind CSS 4 (`@tailwindcss/vite`) |
| Charts | Recharts |
| HTTP | Axios |
| Icons | Lucide React |
| Linting | Oxlint |

---

## Directory structure

```text
frontend/
├── README.md
├── .env.example
├── .oxlintrc.json
├── index.html               # HTML entry point
├── package.json
├── vite.config.js           # Dev server proxy for /api and /health
└── src/
    ├── main.jsx             # React root
    ├── App.jsx              # Auth gate + dashboard UI, fetching, filters, charts, table
    ├── auth.js              # API base URL, token storage, Authorization helpers
    ├── index.css            # Tailwind imports, theme tokens, utilities
    └── components/
        ├── SessionDetailModal.jsx
        ├── AuthScreen.jsx          # Sign-in / sign-up / forgot-password window
        └── AdminAccessModal.jsx    # Admin tokens, users, password-reset console
```

---

## Running locally

The dashboard needs the backend API (default `http://localhost:3000`).

```bash
cd TrainerDashboard/frontend
npm install
npm run dev
```

Open **http://localhost:5173**.

During development, `vite.config.js` proxies `/api` and `/health` to
`http://localhost:3000`, so no CORS setup is required.

### Pointing at a different backend

Create `TrainerDashboard/frontend/.env.local`:

```env
VITE_API_URL=http://localhost:3000
```

`VITE_API_URL` is baked in at build time, so restart the dev server or rebuild after changing it.
When the value is empty (or `/`), the app uses same-origin requests, which is how the
single-project Vercel deployment serves the dashboard and API from one URL.

---

## Scripts

| Command | Purpose |
| :--- | :--- |
| `npm run dev` | Start the Vite development server with HMR |
| `npm run build` | Build the production bundle into `dist/` |
| `npm run preview` | Preview the production build locally |
| `npm run lint` | Run Oxlint |

---

## Authentication and admin console

- On load, `App.jsx` checks `localStorage` keys `cmvr_auth_token` and `cmvr_auth_user`. If they are
  missing, `AuthScreen.jsx` renders the sign-in window before the dashboard mounts.
- **Sign in** posts to `/api/auth/login`; **Sign up** posts to `/api/auth/signup` and requires a
  single-use access token issued by an admin; **Forgot password** submits a reset request, then
  lets the user enter the admin-issued reset code and a new password.
- `auth.js` exports `API_BASE_URL`, `getStoredToken`, `setStoredAuth`, `clearStoredAuth`,
  `applyAuthHeader`, and `authHeaders`. `applyAuthHeader` sets the Axios default
  `Authorization: Bearer <token>` header.
- A stored token is verified with `GET /api/auth/me`; an invalid/expired token is cleared. Any `401`
  from the API triggers logout and returns to the sign-in screen.
- Admin accounts see an **ACCESS TOKENS** button in the dashboard header. It opens
  `AdminAccessModal.jsx`, where admins can view users, generate or revoke signup access tokens,
  review password-reset requests, and issue one-time reset codes (valid for 30 minutes).
- The PDF report link appends `?token=<token>` to the report URL because a normal download link
  cannot add the Axios header.
- The seeded default admin is `coalvradmin@gmail.com` / `admin#VR321` (configured on the backend
  with `DEFAULT_ADMIN_EMAIL` / `DEFAULT_ADMIN_PASSWORD`); new users need an admin-issued token.

---

## What the dashboard shows

- **Header and controls** — CoalMineVR branding, API/offline badge, `LIVE SYNC` toggle (5-second
  polling), manual refresh, signed-in user chip with logout, and the admin **ACCESS TOKENS** entry.
- **KPI cards** — total sessions, average percentage, pass rate for completed sessions, and the
  AR/VR split.
- **Charts** — a score timeline coloured by each session's pass result with the 75–80% pass band,
  and an AR vs VR donut.
- **Session table** — search by session ID, trainee, device, or scenario; filters for mode,
  scenario, and status (`All`, `Passed`, `Failed`, `Live`); columns for score, percentage, pass
  mark, duration, timestamp, and report actions. Training sessions group their attempts under the
  parent row.
- **Session detail modal** — full metadata, result summary, competency table, event timeline, and
  a PDF download button.

---

## Data source and fallback

- `fetchSessions()` calls `GET /api/sessions?limit=250` with the bearer token.
- If that route is unavailable (and the error is not `401`), it falls back to the legacy
  `GET /api/dashboard/results`.
- If the API responds with zero rows, the UI shows an honest empty state and never invents rows.
  Demo sessions and an offline banner are used only when the backend is unreachable. A `401` clears
  the session and returns to sign-in.

The API base URL is resolved in `src/auth.js` (and imported by `App.jsx`):

```js
const RAW_API_URL = import.meta.env.VITE_API_URL;
export const API_BASE_URL = (
  RAW_API_URL === undefined || RAW_API_URL === null
    ? 'http://localhost:3000'
    : RAW_API_URL
).replace(/\/+$/, '');
```

An empty value or `/` means same-origin requests (single-project Vercel deployment).

---

## Styling

- `src/index.css` imports Tailwind v4 and defines the industrial theme tokens, scrollbars, hazard
  stripes, and glow utilities.
- Component styling lives inline in `App.jsx`, `SessionDetailModal.jsx`, `AuthScreen.jsx`, and
  `AdminAccessModal.jsx` using Tailwind classes.
- The UI uses a dark telemetry palette with `#FFD966` amber accents and monospace telemetry
  typography; the authentication window and admin console follow the same visual language.

---

## Building for production

```bash
npm run build
```

The output is written to `dist/`. In the two-project Vercel layout, deploy this folder directly
with **Root Directory** `TrainerDashboard/frontend`, framework **Vite**, and
`VITE_API_URL=https://<backend>.vercel.app`.

For the single-project layout, run `npm run build` from `TrainerDashboard/` instead; that script
builds this app and copies `dist/` into `TrainerDashboard/public/`. See
[`../DEPLOYMENT.md`](../DEPLOYMENT.md) for both options.
