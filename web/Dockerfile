# Web người dùng: build tĩnh bằng Vite rồi phục vụ bằng nginx. Build từ thư mục web/: docker build -t lovespot-web .
FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
# Không chép phòng thử thiết kế /demo vào bản build (chỉ có khi chạy dev, import.meta.env.DEV = false ở đây).
RUN npm run build

FROM nginx:1.27-alpine
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
RUN chmod -R a+rX /usr/share/nginx/html
EXPOSE 80
HEALTHCHECK --interval=30s --timeout=5s --retries=3 CMD wget -q -O /dev/null http://127.0.0.1/ || exit 1
