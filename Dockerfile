FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY src/MixPay.Payments.Api/MixPay.Payments.Api.csproj MixPay.Payments.Api/
RUN dotnet restore MixPay.Payments.Api/MixPay.Payments.Api.csproj
COPY src/MixPay.Payments.Api/ MixPay.Payments.Api/
RUN dotnet publish MixPay.Payments.Api/MixPay.Payments.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "MixPay.Payments.Api.dll"]
