# Web quản trị (Staff, Admin): build tĩnh bằng Vite (base /admin/) rồi phục vụ bằng nginx dưới /admin/.
# Build từ thư mục admin/: docker build -t lovespot-admin .
FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npm run build

FROM nginx:1.27-alpine
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html/admin
# Quyền đọc cho user nginx dù file checkout có quyền gì (lỗi 403 ảnh, 23/11/2026).
RUN chmod -R a+rX /usr/share/nginx/html
EXPOSE 80
HEALTHCHECK --interval=30s --timeout=5s --retries=3 CMD wget -q -O /dev/null http://127.0.0.1/admin/ || exit 1
