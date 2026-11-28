# Personal Daily Work Assistant

A local-first productivity app: **ASP.NET Core Web API + Angular + SQLite**, with all AI running **locally through Microsoft Foundry Local**.
No cloud account, no external AI API, and no silent fallback to one.

Turn unstructured daily notes into reviewed tasks, track blockers, prioritise work, generate end-of-day summaries and weekly reports from your
own records, and ask questions about your work. The database is always the source of truth.

## Features

| Module | What it does |
|---|---|
| **Dashboard** | Live stats, today's focus, weekly completion chart, status distribution, upcoming deadlines, open blockers, recent notes/activity, and an on-demand **AI daily insight**. |
| **Tasks** | CRUD, status/priority, category, tags, dependencies, history; list and Kanban views (drag to change status, persisted); search, filters, sorting; Today / Overdue / Upcoming views; **AI prioritisation** with accept/reject per suggestion. |
| **Daily Notes** | Free-form notes, search, date filter, task links. **Convert to tasks** sends a note to the local model and shows a *review screen* — nothing is created until you confirm. |
| **Blockers** | Track, link to tasks, resolve with notes, reopen; shown on the dashboard. |
| **Daily Summary** | Generate from the day's real data, edit, save, copy, export Markdown/PDF. |
| **Weekly Reports** | Same, for a Monday–Sunday week, with the eight requested sections. |
| **AI Assistant** | Chat over your data: exact questions use database queries, open-ended ones use semantic search (embeddings) over notes and saved summaries. Answers cite their sources. |
| **Settings** | Start/retry local AI, see download progress, choose models, re-index search. |

AI availability is always visible (header chip: *ready / starting / loading model / offline / error*). **If the model is unavailable, tasks, notes and
blockers keep working**, and AI actions explain why they are disabled.

## Prerequisites

| Tool | Version used |
|---|---|
| .NET SDK | 9.0+ (projects target `net9.0`, compatible with Visual Studio 2022) |
| Node.js / npm | 24.x / 11.x |
| Angular CLI | 21.x |
| Foundry Local | **Nothing to install.** The .NET SDK (`Microsoft.AI.Foundry.Local` 2.5) bundles the runtime. |

## Run

Backend — http://localhost:5296 (Swagger at `/swagger` in Development):

```powershell
dotnet run --project PersonalWorkAssistant/src/PersonalWorkAssistant.API
```

Frontend — http://localhost:4200 (proxies `/api` to the backend):

```powershell
cd personal-work-assistant-ui
npm install
npm start
```

### First start and model download

On start the API begins loading the local models **in the background** (the app is usable immediately). The first time, Foundry Local downloads them:

| Purpose | Default model (config key) | Size |
|---|---|---|
| Chat / text generation | `qwen2.5-1.5b` (`AI:ChatModel`) | ≈ 1.8 GB |
| Embeddings (semantic search) | `qwen3-embedding-0.6b` (`AI:EmbeddingModel`) | ≈ 0.5 GB |

Progress shows in the header chip and on **Settings**. Models are cached in `C:\Users\<you>\.PersonalWorkAssistant` and reused afterwards.
Set `AI:AutoInitialize` to `false` if you prefer to start AI manually from Settings.

Everything runs on **CPU** unless a GPU execution provider is available. Expect roughly 15–20 tokens/second with the default model:
note conversion ≈ 30 s, a daily summary ≈ 15 s, a chat answer ≈ 10 s. Larger models write better and are slower — pick one in **Settings → Models**
(e.g. `qwen2.5-7b`, `phi-4-mini`, `qwen3-4b`) or in configuration.

## Configuration

Defaults live in `PersonalWorkAssistant/src/PersonalWorkAssistant.API/appsettings.json`. Put machine-specific overrides in
`appsettings.Local.json` next to it (git-ignored; Settings writes the chosen models there):

```json
{
  "ConnectionStrings": { "Default": "Data Source=D:/data/workassistant.db" },
  "AI": {
    "ChatModel": "qwen2.5-7b",
    "EmbeddingModel": "qwen3-embedding-0.6b",
    "Temperature": 0.2,
    "MaxOutputTokens": 700,
    "RequestTimeoutSeconds": 240,
    "AutoInitialize": true,
    "ModelCacheDir": "",
    "InteractionRetentionDays": 30
  }
}
```

Model names are configuration only; they are not hardcoded anywhere in the code. An empty `EmbeddingModel` disables semantic search (keyword search is used).

## Database and migrations

SQLite database: `PersonalWorkAssistant/src/PersonalWorkAssistant.API/App_Data/workassistant.db`, created on first start. Pending EF Core migrations are
applied at every startup. Timestamps are stored in UTC; "today" and week boundaries follow your browser's time zone (sent as `X-Time-Zone`).

EF Core tools are pinned in a local tool manifest:

```powershell
cd PersonalWorkAssistant
dotnet tool restore
dotnet tool run dotnet-ef migrations add <Name> --project src/PersonalWorkAssistant.Infrastructure --output-dir Persistence/Migrations
dotnet tool run dotnet-ef database update --project src/PersonalWorkAssistant.Infrastructure --connection "Data Source=src/PersonalWorkAssistant.API/App_Data/workassistant.db"
```

## How the AI is kept honest

Small local models make things up, so the app never trusts raw model output. These rules were validated against the real `qwen2.5-1.5b` model:

- **Review before saving.** Note → tasks shows an editable review screen; tasks and blockers are only created when you confirm. Priority and due-date changes
  from prioritisation are suggestions you accept or reject; AI never changes due dates.
- **No invented priorities or deadlines.** A priority is kept only if the supporting sentence in your note states one. Due dates are *computed* from the note's
  own words ("tomorrow", "by Friday", an explicit date), never taken from the model. Items the note doesn't support are discarded and counted in a warning.
- **Tolerant parsing.** The model's JSON may arrive as an object, array, or inside code fences/reasoning tags; invalid replies get one repair retry, then a clear error.
- **Reports are built from the database.** Completed / in progress / pending / blockers / resolved lists, counts, overviews and plans are computed. The model writes
  only accomplishments, follow-ups and learnings, and each bullet is checked against the facts; "finished/fixed" claims need a completed record or a note that says so.
  Sections without data say **No information recorded.** and never call the model. Every report lists the records it was based on.
- **Chat uses the database for exact questions** (pending, overdue, blockers, "what did I work on yesterday", focus) and semantic search for open-ended ones.
  Model answers are verified against the retrieved records; if they don't match, the matching records are shown instead. If AI is offline, exact questions still work.
- **Privacy.** Note contents are not logged. Only AI call metadata (feature, duration, success) is stored, for 30 days, never prompts or answers.

## Tests

```powershell
dotnet test PersonalWorkAssistant                          # unit + integration (SQLite + scripted model stand-in)
cd personal-work-assistant-ui; npx ng test --watch=false   # Angular component and logic tests
```

Integration tests run the real API pipeline and database against a **scripted stand-in for the model** so AI features are deterministic; the product itself never fakes AI.

> On Windows, run the Angular tests from PowerShell. Git Bash passes a lowercase drive letter that makes Vitest fail with "failed to find the runner".

## Troubleshooting

- **Header says "AI error"** — open Settings for the message. Common causes: no internet on the first run (model download), or low disk/RAM. Use **Retry**.
- **Build error "file is locked by PersonalWorkAssistant.API"** — stop the running API (including a Visual Studio debug session) before building from the command line.
- **`winget install Microsoft.FoundryLocal` fails (404)** — not needed; the SDK includes the runtime.
- **PDF export** uses QuestPDF under its Community licence, intended for personal / small-organisation use.

## Layout

```
PersonalWorkAssistant/
  src/Domain          entities, enums
  src/Application     DTOs, services, validators, AI logic (prompts, grounding, retrieval, chat)
  src/Infrastructure  EF Core + SQLite, migrations, Foundry Local runtime, PDF export
  src/API             thin controllers, middleware
  tests/              UnitTests, IntegrationTests
personal-work-assistant-ui/   Angular app (core / shared/ui / layout / features)
```
