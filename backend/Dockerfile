# Build từ thư mục backend/: docker build -t lovespot-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/Lovespot.Api/Lovespot.Api.csproj
RUN dotnet publish src/Lovespot.Api/Lovespot.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
# Chuỗi kết nối và Jwt__SigningKey truyền qua biến môi trường (ECS lấy từ Secrets Manager).
ENTRYPOINT ["dotnet", "Lovespot.Api.dll"]
