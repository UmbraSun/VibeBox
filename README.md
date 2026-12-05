# VibeBox

VibeBox — A platform for communication, media file sharing, and video calls. In terms of user workflow, it is structured around workspaces, channels, and one-on-one or group conversations.

## Project Goal

This project is intended as a pet project for technology demonstration, as well as an educational project for exploring and working with video conferencing and file-sharing systems.

## Technologies

- **Backend:** .NET 10, ASP.NET Core, Clean Architecture, CQRS/MediatR, Entity Framework Core.
- **Frontend:** React, TypeScript, Vite.
- **Database:** PostgreSQL.
- **Realtime:** SignalR.
- **Calls:** LiveKit.
- **Media storage:** S3-compatible object storage.

## Core Features

- Authentication with access and refresh tokens.
- User profiles: display names, avatars, and password change.
- Search across messages, channels, and spaces.
- Workspaces, members, and text/audio channels.
- One-on-one and group messaging.
- Messages, replies, reactions, and attachments.
- Message history, pagination, and unread message counters.
- Realtime updates via SignalR.
- Video calls via LiveKit.

## Documentation

- [Architecture](docs/ARCHITECTURE.md)
- [Project Status](docs/STATUS.md)
- [Development Guidelines](docs/DEVELOPMENT.md)
- [Deployment](docs/DEPLOYMENT.md)
- [Scaling and Fault Tolerance](docs/SCALING.md)

## Local API Addresses

- HTTPS: `https://localhost:7011`
- HTTP: `http://localhost:5213`

Do not store secrets, real tokens, and passwords in the documentation or repository.
