# Builds the client and serves it with Caddy, which also proxies the API (see deploy/Caddyfile).
FROM node:24-alpine AS build
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci

COPY . .
# The client is served from the API's origin, so relative URLs are enough.
ARG VITE_API_BASE_URL=/api
ARG VITE_MESSAGE_HUB_URL=/hubs/messages
ENV VITE_API_BASE_URL=$VITE_API_BASE_URL \
    VITE_MESSAGE_HUB_URL=$VITE_MESSAGE_HUB_URL
RUN npm run build

FROM caddy:2-alpine
COPY --from=build /app/dist /srv
