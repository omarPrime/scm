# deploy.ps1 - Automated local Build, Test & Deploy Script
$ErrorActionPreference = "Stop"

Write-Host "==============================================================" -ForegroundColor Cyan
Write-Host " SCM-4008 Automated CI/CD Pipeline" -ForegroundColor Cyan
Write-Host " Student: Omar Youssef | ID: 2124007 | Project: Events (N=4008)" -ForegroundColor Cyan
Write-Host "==============================================================" -ForegroundColor Cyan

# 1. Restore & Build
Write-Host "`n[STEP 1] Building .NET Solution..." -ForegroundColor Yellow
dotnet restore SCM-4008.sln
dotnet build SCM-4008.sln -c Release --no-restore
if ($LASTEXITCODE -ne 0) {
    Write-Host "[ERROR] Build failed! Stopping pipeline." -ForegroundColor Red
    exit 1
}

# 2. Run Tests
Write-Host "`n[STEP 2] Running Automated Test Suite..." -ForegroundColor Yellow
dotnet test Tests/Tests.csproj -c Release --no-build --logger "console;verbosity=normal"
if ($LASTEXITCODE -ne 0) {
    Write-Host "[ERROR] Tests failed! Stopping pipeline." -ForegroundColor Red
    exit 1
}
Write-Host "[SUCCESS] All tests passed!" -ForegroundColor Green

# 3. Build Docker Images (if Docker is present)
$dockerAvailable = Get-Command docker -ErrorAction SilentlyContinue
if ($dockerAvailable) {
    Write-Host "`n[STEP 3] Building Docker Images..." -ForegroundColor Yellow
    docker build -t scm-4008-service-b:latest -f ServiceB/Dockerfile .
    docker build -t scm-4008-service-a:latest -f ServiceA/Dockerfile .

    # Load into kind cluster if kind is active
    $kindAvailable = Get-Command kind -ErrorAction SilentlyContinue
    if ($kindAvailable) {
        Write-Host "`n[STEP 4] Loading Images into kind cluster..." -ForegroundColor Yellow
        kind load docker-image scm-4008-service-b:latest
        kind load docker-image scm-4008-service-a:latest
    }
} else {
    Write-Host "`n[STEP 3] Docker not in PATH; skipping container build." -ForegroundColor DarkYellow
}

# 4. Deploy to Kubernetes (if kubectl is present)
$kubectlAvailable = Get-Command kubectl -ErrorAction SilentlyContinue
if (-not $kubectlAvailable) {
    $vsKubectl = "C:\Users\Omar Prime\.vs-kubernetes\tools\kubectl\kubectl.exe"
    if (Test-Path $vsKubectl) {
        $kubectlAvailable = $vsKubectl
    }
}

if ($kubectlAvailable) {
    Write-Host "`n[STEP 5] Deploying Manifests to Kubernetes Namespace scm-4008..." -ForegroundColor Yellow
    & $kubectlAvailable apply -f k8s/namespace.yaml
    & $kubectlAvailable apply -f k8s/secret.yaml
    & $kubectlAvailable apply -f k8s/service-b.yaml
    & $kubectlAvailable apply -f k8s/service-a.yaml
} else {
    Write-Host "`n[STEP 5] kubectl not available; skipping cluster deployment." -ForegroundColor DarkYellow
}

Write-Host "`n==============================================================" -ForegroundColor Green
Write-Host " Pipeline Finished Successfully!" -ForegroundColor Green
Write-Host "==============================================================" -ForegroundColor Green
