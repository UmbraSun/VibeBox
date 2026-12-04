# Development Guidelines

Brief agreements for further work on VibeBox.

## General Rules

- Maintain the existing architecture and project style.
- Before changing existing functionality, consider previously accepted decisions and the current implementation.
- Do not add abstractions, libraries and infrastructure without specific necessity.
- Do not create empty folders, stubs and test projects without separate solution.
- Related changes should be performed in a coordinated manner: backend/API/DTO, then frontend and integration testing.
- Do not change unrelated parts of the project within the scope of a single task.

## Backend

- Follow the separation of `Domain`, `Application`, `Infrastructure`, `Api`.
- Place business scenarios in `Application`; access to the database and external services — through interfaces and implementations in `Infrastructure`.
- Format PostgreSQL schema changes as EF Core migrations.
- For operations involving user data, verify authorization and resource ownership.
- For files, consider streaming processing, size limitations, and cleanup on errors.
- Do not place secrets and connection strings with passwords in the source code.

## Frontend

- Use React + TypeScript and the existing `src` structure.
- Use the alias `@` for imports from `src`.
- Maintain the existing API clients, hooks, Zustand store and SignalR integration; do not duplicate existing logic.
- Consider loading states, errors, empty data and realtime updates.
- Maintain the dark visual theme of the interface.

## Checks

After backend changes:

```bash
dotnet build
```

After frontend changes:

```bash
npm run build
```

The frontend build includes a TypeScript check (`tsc -b`) and a Vite build.

After database changes, check and apply the corresponding migration. After API changes, verify the affected scenarios on the frontend.

## Updating Documentation

- `ARCHITECTURE.md` should only be modified when there are changes to the architecture or key technical solutions.
- `STATUS.md` should be updated after completing a functional stage.
- `DEVELOPMENT.md` should only be changed when there are modifications to the general development rules.
- Do not copy large fragments of source code into the documentation: the code remains the primary source of truth.
