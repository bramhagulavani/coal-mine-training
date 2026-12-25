# Documentation Index

This folder holds the detailed references for the two simulated VR drills. For setup and a project
overview, start at the root [`README.md`](../README.md). For architecture, data flow, API,
authentication, and configuration, read [`context.md`](../context.md). For a feature snapshot,
recent changelog, and roadmap, read [`Updated_context.md`](../Updated_context.md).

| Document | Audience | Contents |
| :--- | :--- | :--- |
| [Root README](../README.md) | Everyone | What the project is, how to run the app and dashboard, dashboard auth, feature list, deployment links |
| [Technical context](../context.md) | Developers | Full architecture, Unity scenes and scripts, telemetry layer, backend, database schema, dashboard auth, API, configuration, roadmap |
| [Updated context & changelog](../Updated_context.md) | Developers, reviewers | Feature snapshot, completed milestones, Recent Changelog (Dec 2026), remaining roadmap |
| [Scenario 01](scenario1.md) | Developers, trainers | Roof fall, toxic gas, self-rescuer, smoke-maze evacuation; phases, scoring, controls, configuration |
| [Scenario 02](scenario2.md) | Developers, trainers | Controlled blasting and misfire protocol; phases, scoring ledger, HUD, audio/haptics, sync |
| [Dashboard guide](../TrainerDashboard/README.md) | Developers, operators | Backend API, auth routes, canonical MongoDB model, migration script, run commands, dashboard behaviour, deployment |
| [Frontend guide](../TrainerDashboard/frontend/README.md) | Frontend developers | React structure, auth flow/admin console, scripts, environment variables, proxy, styling, fallback behaviour |
| [Deployment guide](../TrainerDashboard/DEPLOYMENT.md) | Operators | MongoDB Atlas, Vercel single/two-project layouts, Render, environment variables, migration, troubleshooting |

## Suggested reading order

1. **New to the project** — root `README.md`, then `context.md` sections 1–4, then the changelog in
   `Updated_context.md`.
2. **Working on a scenario** — `context.md` sections 5–8, then the matching scenario README.
3. **Working on telemetry, auth, or the dashboard** — `context.md` sections 9–12, then the
   dashboard and frontend guides.
4. **Deploying or migrating an existing database** — `TrainerDashboard/DEPLOYMENT.md` and the
   database/migration sections of `TrainerDashboard/README.md`.
