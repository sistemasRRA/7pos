# 7Pos: notes for Claude Code

A point-of-sale system for a laundry and dry-cleaning franchise, built by one developer. .NET 8 Blazor Server with EF Core 8 on PostgreSQL. Read these first; this file only adds how we work together:
- [CONTRIBUTING.md](CONTRIBUTING.md): language, where code goes, Razor conventions, feature order, migrations, branches, commits
- [docs/architecture.md](docs/architecture.md): the projects and the folders by business area
- [docs/roadmap.md](docs/roadmap.md): what is built, what is on hold, and the open client questions
- [docs/glossary.md](docs/glossary.md): the client's Spanish terms and their English code names

## The developer
- A frontend developer (React, TSX, Tailwind), new to Blazor and to databases. **Explain Blazor, EF Core and SQL ideas by comparing them to React**, briefly.
- Follow **standard .NET / Blazor conventions** over React habits. When they suggest a React-style pattern, say honestly what works in Blazor and what doesn't, recommend the standard, and don't reopen it once decided.
- They write in English. Replies and docs are in English; **everything on screen is Spanish**; code is English.

## How we work
- **One feature at a time.** Don't start a new feature while a branch is unmerged (`git log dev..<branch>`). A feature is done when it is built, tested and documented, the developer did the PR's manual checks, it is merged into `dev`, and its open questions are recorded.
- **The redesign goes by parts, each its own branch from `dev`** (`feature/design-sidebar` with the design tokens, `feature/design-components`, then one per screen), merged into `dev` when done. No long-lived design branch; `dev` may look half-redesigned meanwhile (developer's decision, 2026-12-10). The design source is the Figma kit "Vendorin – POS Dashboard UI Kit", shared as screenshots (no Figma connection).
- Branch from the latest `dev`. **Split commits by section** (for example: spec, rules + tests, UI, docs), and **every commit must build and pass its tests on its own**. Check with:
  ```bash
  git rebase dev --exec 'dotnet build -v q && dotnet test --no-build'
  ```
  This takes several minutes, so run it in the background.
- **Claude never pushes, opens PRs or merges.** Write the PR description to `~/pr-<feature>.md` and open it with `code -r`. It should cover: summary, changes, database, how it was tested (with a manual-check list in Spanish UI terms), notes and open questions.
- After the developer merges, check `dev`: fetch, look at the log, build, and run the tests.
- Rules go in Core services and are **written test-first**. Tests run on a real PostgreSQL (`TestDatabase`), with `FakeTimeProvider`. For concurrency fixes, prove the test fails without the lock.

## Client documents and answers
- The client's PDFs and diagrams in `docs/specs/` are a **guide, not a contract** ([ADR 0006](docs/decisions/0006-specs-as-guide.md)).
- Every round of client answers goes in a **new dated file** in `docs/specs/`: their text **word for word** (usually Spanish), then our interpretation and follow-up questions. Questions for the client are written **in Spanish, ready to send**.
- A feature waiting on the client is marked ⏸ in the roadmap, with its questions recorded. Then move on to something that doesn't depend on it.

## Local setup
- PostgreSQL runs in WSL. The connection string lives in `dotnet user-secrets` (not in the repo); see [docs/getting-started.md](docs/getting-started.md).
- Run: `dotnet run --project src/SevenPos.Web`. Demo PINs: Admin `1234`, Mercadotecnia `5678`.
- After a schema change, refresh the diagram: `python3 tools/db_diagram.py`.
