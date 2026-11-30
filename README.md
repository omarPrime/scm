# SCM-4008: Microservices and API Integration

**Course:** Software Configuration Management (Dr. Youssef Senousy)  
**Student Name:** Omar Youssef  
**Student ID:** `2124007`  
**Assignment Number (N):** `4008` (calculated from last 4 digits `4007` + 1)  
**Assigned Project:** **Events: Booking / Ticket capacity** (Last digit: `7`)  
**Assigned Business Rule:** **Reserve no more than 3 seats per booking**  
**Repository:** `SCM-4008`  
**Kubernetes Namespace:** `scm-4008`  

---

## 1. Project Overview & Architecture

The application is a distributed microservice system consisting of two independently runnable services implementing 4 distinct API paradigms operating on the same underlying data:

```
                  +----------------------------------------------+
                  |                 Service A                    |
                  |              (Transactions)                  |
                  |                                              |
                  |  [REST API]       [SOAP 1.1]    [WebSocket]  |
                  |  (Port 5001)      (Port 5001)   (Port 5001)  |
                  |  Swagger/OpenAPI   WSDL          JWT Auth    |
                  +-----------------------+----------------------+
                                          |
                                          | gRPC (HTTP/2 h2c)
                                          | Contract: ticketcapacity.proto
                                          v
                  +----------------------------------------------+
                  |                 Service B                    |
                  |             (Ticket Capacity)                |
                  |                                              |
                  |  [gRPC Service] (Port 5002)                  |
                  |  - Atomic Reservations (Max 3 seats)         |
                  |  - Duplicate Release Prevention              |
                  |  - State Rollback on Failure                 |
                  +----------------------------------------------+
```

### Initial Configuration & Seed Data
Calculated per assignment specification:
* **Initial Capacity Formula:** $N + 20 = 4008 + 20 = 4028$ for Resource 1. Next two resources have $+5$ and $+10$ seats.
* **Resource 1:** `4008-R1` — Initial Capacity: **4028** seats
* **Resource 2:** `4008-R2` — Initial Capacity: **4033** seats
* **Resource 3:** `4008-R3` — Initial Capacity: **4038** seats
* **Business Rule Limit:** **Maximum 3 seats per booking** ($1 \le \text{seats} \le 3$)

---

## 2. Technology Stack & Dependency Versions

| Component | Technology | Version | Purpose |
| :--- | :--- | :--- | :--- |
| **Runtime & SDK** | .NET SDK | 9.0.100 | Cross-platform runtime and compiler |
| **gRPC Server & Client** | Grpc.AspNetCore | 2.85.0 | High-performance RPC communication between Service A and B |
| **Protocol Buffers** | Google.Protobuf / Grpc.Tools | 3.36.2 / 2.85.0 | Typed proto3 contract and stub generation |
| **SOAP 1.1 Service** | CoreWCF (Http & Primitives) | 1.6.0 / 1.9.2 | WCF implementation on ASP.NET Core with WSDL generation |
| **REST Security** | Microsoft.AspNetCore.Authentication.JwtBearer | 9.0.0 | Signed JWT authentication and role validation |
| **OpenAPI / Swagger** | Swashbuckle.AspNetCore | 6.6.2 | Interactive API documentation and specification |
| **Unit Testing** | xUnit & Microsoft.NET.Test.Sdk | 2.9.2 / 17.11.1 | Automated test runner and assertion framework |
| **Containerization** | Docker | Linux Container | Multi-stage Dockerfiles for both services |
| **Orchestration** | Kubernetes | v1.31.0 | Deployments, Services, Secrets, and Namespace manifests |
| **CI/CD** | Jenkins Pipeline | 2.580.2 | Automated checkout, build, test, containerize, and deploy |

---

## 3. Quick Start & Local Execution

### Prerequisites
* .NET 9 SDK installed
* Git

### Step 1: Clone and Build Solution
```powershell
git clone https://github.com/omarPrime/SCM-4008.git
cd SCM-4008
dotnet restore SCM-4008.sln
dotnet build SCM-4008.sln
```

### Step 2: Run Automated Tests
```powershell
dotnet test Tests/Tests.csproj --logger "console;verbosity=normal"
```

### Step 3: Run the Services Locally

**Terminal 1 (Service B - gRPC Ticket Capacity on port 5002):**
```powershell
cd ServiceB
dotnet run
```

**Terminal 2 (Service A - REST, SOAP, WebSocket on port 5001):**
```powershell
cd ServiceA
dotnet run
```

---

## 4. API Endpoints & Usage

### 4.1 REST API (Service A: `http://localhost:5001`)
* **Swagger UI:** `http://localhost:5001/swagger`
* `GET /api/bookings`: List all bookings (Requires JWT)
* `GET /api/bookings/{id}`: Get booking by ID (Requires JWT)
* `POST /api/bookings`: Create booking (Requires JWT, enforces max 3 seats rule)
* `PUT /api/bookings/{id}`: Update booking (Requires Admin role, enforces max 3 seats rule)
* `DELETE /api/bookings/{id}`: Cancel booking and release seats (Requires Admin role)
* `POST /api/bookings/reset`: Reset all bookings and capacities to initial state
* `GET /api/bookings/availability/{resourceId}`: Query current live capacity via gRPC to Service B

### 4.2 SOAP 1.1 API (Service A: `http://localhost:5001/AvailabilityService.svc`)
* **WSDL Document:** `http://localhost:5001/AvailabilityService.svc?wsdl`
* **Static WSDL File:** Located at `wsdl/AvailabilityService.wsdl`
* **SOAPAction:** `"http://scm4008.events/ticketcapacity/AvailabilityService/GetAvailability"`
* **Example Request:**
```xml
<?xml version="1.0" encoding="utf-8"?>
<soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:tem="http://scm4008.events/ticketcapacity">
   <soapenv:Header/>
   <soapenv:Body>
      <tem:GetAvailability>
         <tem:resourceId>4008-R1</tem:resourceId>
      </tem:GetAvailability>
   </soapenv:Body>
</soapenv:Envelope>
```

### 4.3 WebSocket Real-Time API (Service A: `ws://localhost:5001/ws`)
* **Handshake Authentication:** Pass JWT token via query param `ws://localhost:5001/ws?token=<JWT>` or `Authorization: Bearer <JWT>` header.
* **Subscribe Request:**
```json
{ "action": "subscribe", "resourceId": "4008-R1" }
```
* **Real-Time Notification Event:**
```json
{
  "transactionId": "b8a92cb7-91a0-406b-b435-0de3bc3e51dc",
  "resourceId": "4008-R1",
  "eventType": "CREATED",
  "remainingCapacity": 4025,
  "timestamp": "2026-11-30T20:15:00Z"
}
```

### 4.4 gRPC Contract (Service B: `http://localhost:5002`)
* Defined in `Protos/ticketcapacity.proto`:
  * `GetAvailability`: Queries remaining seats.
  * `Reserve`: Atomically decrements capacity (validates $1 \le \text{seats} \le 3$).
  * `Adjust`: Adjusts seats delta (validates $1 \le \text{seats} \le 3$).
  * `Release`: Re-credits capacity and guards against duplicate release.
  * `Reset`: Reinitializes state to initial seed capacities.

---

## 5. Security & JWT Token Generation

Task 5 specifies signed JWT access tokens with validation of signature, expiry, issuer, and audience. PUT and DELETE are restricted to the `Admin` role.

### Generate Tokens:
Run the standalone generator script:
```powershell
py -3 scripts/generate_tokens.py
```
Or call the HTTP endpoint:
```bash
curl -X POST http://localhost:5001/api/auth/token -H "Content-Type: application/json" -d "{\"username\": \"omar\", \"role\": \"Admin\", \"expiryMinutes\": 60}"
```

---

## 6. Testing & Verification

### Run the .NET Test Suite:
```powershell
dotnet test Tests/Tests.csproj --logger "console;verbosity=normal"
```

### Run the Interactive Console Client:
```powershell
cd ConsoleClient
dotnet run
```
Provides:
1. Automated execution of all REST CRUD operations, business rule validation, insufficient capacity rollback, role restrictions (403 Forbidden check), and SOAP query/fault.
2. Real-time WebSocket event listener.

---

## 7. Docker & Kubernetes Deployment

### Docker Build & Run (via Docker Compose):
```powershell
docker compose build
docker compose up -d
```
Images created:
* `scm-4008-service-a:latest`
* `scm-4008-service-b:latest`

### Kubernetes Cluster Deployment:
```powershell
kubectl apply -f k8s/namespace.yaml
kubectl apply -f k8s/secret.yaml
kubectl apply -f k8s/service-b.yaml
kubectl apply -f k8s/service-a.yaml
kubectl get pods -n scm-4008
```

---

## 8. CI/CD Pipeline (Jenkinsfile)

The repository includes a declarative `Jenkinsfile` with the following automated stages:
1. **Checkout:** Clones the Git commit from SCM.
2. **Build Solution:** Executes `dotnet build SCM-4008.sln -c Release`.
3. **Run Tests:** Executes automated tests via `dotnet test Tests/Tests.csproj`. Pipeline halts on any failure.
4. **Build Docker Images:** Builds versioned images `scm-4008-service-a` and `scm-4008-service-b`.
5. **Deploy to Kubernetes:** Deploys manifests to namespace `scm-4008` and waits for rollout status confirmation.

---

## 9. Sources & Acknowledgments

* **ASP.NET Core & gRPC Documentation:** Microsoft Learn (https://learn.microsoft.com/aspnet/core/grpc)
* **CoreWCF:** Official CoreWCF Project (https://github.com/CoreWCF/CoreWCF)
* **Protocol Buffers Specification:** Google Protobuf proto3 Guide (https://protobuf.dev)
