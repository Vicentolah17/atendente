# Imagem da Api (que também roda os workers da fila, dos avisos e da retenção) e, no alvo
# "migracoes", o programa que aplica as migrations no banco antes de a Api subir.
#   docker build -t atendente-api .
#   docker build --target migracoes -t atendente-migracoes .
# A configuração de produção (banco, chaves, segredos) entra por variável de ambiente: nada de segredo na imagem.

# ---- build: SDK completo, só para compilar e publicar ----
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src

# Primeiro só os arquivos de projeto: enquanto as dependências não mudarem, o restore vem do cache do Docker.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Atendente.Domain/Atendente.Domain.csproj src/Atendente.Domain/
COPY src/Atendente.Application/Atendente.Application.csproj src/Atendente.Application/
COPY src/Atendente.Infrastructure/Atendente.Infrastructure.csproj src/Atendente.Infrastructure/
COPY src/Atendente.Api/Atendente.Api.csproj src/Atendente.Api/
RUN dotnet restore src/Atendente.Api/Atendente.Api.csproj

# Os prompts entram no assembly da Application como recurso embutido.
COPY prompts/ prompts/
COPY src/ src/
RUN dotnet publish src/Atendente.Api/Atendente.Api.csproj \
        --configuration Release \
        --no-restore \
        --output /app \
        -p:UseAppHost=false

# Pasta das chaves do Data Protection, criada aqui porque a imagem final não tem shell.
RUN mkdir -p /keys

# ---- bundle: as migrations do EF Core num executável só ----
FROM build AS bundle
COPY dotnet-tools.json ./
# O dotnet ef roda o Program.cs para achar o DbContext, e o Program exige uma connection string.
# Gerar o bundle não conecta no banco: este valor de mentira vale só para este comando e não fica na imagem.
RUN dotnet tool restore \
    && ConnectionStrings__Postgres="Host=somente-no-build;Database=atendente" dotnet ef migrations bundle \
        --project src/Atendente.Infrastructure \
        --startup-project src/Atendente.Api \
        --configuration Release \
        --output /efbundle

# ---- migracoes: roda uma vez a cada deploy e termina ----
# Lê o banco de ConnectionStrings__Postgres, como a Api. Migration já aplicada não roda de novo.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS migracoes
WORKDIR /app
COPY --from=bundle /efbundle ./efbundle
USER $APP_UID
ENTRYPOINT ["./efbundle"]

# ---- final: só o runtime do ASP.NET, sem shell e sem root ----
# Chiseled: Ubuntu mínimo, sem gerenciador de pacotes. O "-extra" traz tzdata e ICU,
# necessários para o fuso de cada clínica (ex.: America/Araguaina).
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS final
WORKDIR /app

# As chaves que abrem os tokens das clínicas precisam sobreviver a cada deploy: monte um volume aqui.
COPY --from=build --chown=$APP_UID:$APP_UID /keys /var/lib/atendente/keys
ENV DataProtection__DiretorioDasChaves=/var/lib/atendente/keys

COPY --from=build /app .

# A imagem já roda como o usuário sem privilégios "app" e escuta na 8080 (HTTP).
# O HTTPS fica com o proxy na frente.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Atendente.Api.dll"]
