# AI_service (FastAPI) cho docker-compose local và staging. Build từ thư mục gốc repo (context "."), chỉ lấy code trong AI_service/
# (xem Dockerfile.dockerignore): dữ liệu cào KHÔNG đóng vào image, compose mount thư mục dữ liệu vào /data (chỉ đọc, AI_DATA_DIR=/data).
#   docker compose --profile ai up -d --build ai-service          (local)
#   docker-compose.staging.yml: service ai-service                (staging, docs/deploy-staging.md mục 12)
FROM python:3.12-slim

ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    PIP_NO_CACHE_DIR=1

WORKDIR /app
COPY AI_service/requirements.txt ./requirements.txt
RUN pip install --no-cache-dir -r requirements.txt

COPY AI_service/ ./
COPY deploy/ai-service/start.sh /usr/local/bin/start-ai-service
# Code chạy bằng user aiservice: mọi file phải đọc được (COPY giữ quyền file lúc checkout; file 600 thì user này không đọc được).
RUN chmod -R a+rX /app \
    && chmod +x /usr/local/bin/start-ai-service \
    && useradd --system --no-create-home --uid 10001 aiservice \
    && mkdir -p /app/data && chown aiservice /app/data
USER aiservice

EXPOSE 8000
# Không cần curl: dùng Python có sẵn trong image.
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
  CMD python -c "import urllib.request,sys; sys.exit(0 if urllib.request.urlopen('http://127.0.0.1:8000/health', timeout=4).status == 200 else 1)"
ENTRYPOINT ["start-ai-service"]
