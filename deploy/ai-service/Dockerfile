# AI_service (FastAPI) cho docker-compose local. Build từ thư mục gốc repo (context "."), chỉ lấy code trong AI_service/
# (xem Dockerfile.dockerignore): dữ liệu cào KHÔNG đóng vào image, compose mount ./data vào /data (chỉ đọc, AI_DATA_DIR=/data).
#   docker compose --profile ai up -d --build ai-service
FROM python:3.12-slim

ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    PIP_NO_CACHE_DIR=1

WORKDIR /app
COPY AI_service/requirements.txt ./requirements.txt
RUN pip install --no-cache-dir -r requirements.txt

COPY AI_service/ ./
COPY deploy/ai-service/start.sh /usr/local/bin/start-ai-service
RUN chmod +x /usr/local/bin/start-ai-service \
    && useradd --system --no-create-home --uid 10001 aiservice \
    && mkdir -p /app/data && chown aiservice /app/data
USER aiservice

EXPOSE 8000
# Không cần curl: dùng Python có sẵn trong image.
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
  CMD python -c "import urllib.request,sys; sys.exit(0 if urllib.request.urlopen('http://127.0.0.1:8000/health', timeout=4).status == 200 else 1)"
ENTRYPOINT ["start-ai-service"]
