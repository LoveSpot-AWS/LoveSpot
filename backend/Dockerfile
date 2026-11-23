# Build từ thư mục backend/. Ba đích:
#   docker build --target api     -t lovespot-api .
#   docker build --target migrate -t lovespot-migrate .
#   docker build --target tools   -t lovespot-tools .   (Lovespot.Tools: nạp quán; compose staging profile tools, chạy tay)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/Lovespot.Api/Lovespot.Api.csproj
RUN dotnet publish src/Lovespot.Api/Lovespot.Api.csproj -c Release -o /app --no-restore

# Gói migration EF chạy độc lập (không cần SDK lúc chạy).
FROM build AS bundle
RUN dotnet tool install --global dotnet-ef --version 10.0.14
ENV PATH="${PATH}:/root/.dotnet/tools"
RUN dotnet ef migrations bundle --project src/Lovespot.DataAccess --startup-project src/Lovespot.Api \
    --configuration Release --self-contained -r linux-x64 -o /efbundle

# Chạy một lần khi khởi động: migration, rồi db/sql/001, 002 (trigger nhật ký), rồi seed staging nếu SEED_STAGING=true.
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0 AS migrate
RUN apt-get update && apt-get install -y --no-install-recommends postgresql-client && rm -rf /var/lib/apt/lists/*
WORKDIR /migrate
COPY --from=bundle /efbundle ./efbundle
COPY db/sql/001_audit_logs.sql db/sql/002_enable_audit.sql db/sql/staging_seed.sql ./sql/
COPY db/migrate.sh ./migrate.sh
RUN chmod +x ./migrate.sh ./efbundle
ENTRYPOINT ["./migrate.sh"]

# Lovespot.Tools (import-places, BR-PLC-17, 18, 23). Cần ASP.NET runtime (Tools tham chiếu Microsoft.AspNetCore.App).
# Môi trường chọn bằng DOTNET_ENVIRONMENT (appsettings.{môi trường}.json được publish cùng).
FROM build AS tools-build
RUN dotnet publish src/Lovespot.Tools/Lovespot.Tools.csproj -c Release -o /tools

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS tools
WORKDIR /tools
COPY --from=tools-build /tools .
ENTRYPOINT ["dotnet", "Lovespot.Tools.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
# Cấu hình (chuỗi kết nối, khóa) truyền qua biến môi trường; không có bí mật trong image.
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/8080 && printf "GET /health HTTP/1.0\r\n\r\n" >&3 && grep -q "200 OK" <&3' || exit 1
ENTRYPOINT ["dotnet", "Lovespot.Api.dll"]
