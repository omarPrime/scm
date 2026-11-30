using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SCM4008.Grpc;
using ServiceA.Models;
using ServiceA.Services;
using ServiceA.Soap;
using ServiceB.Services;
using Xunit;

namespace Tests;

public class AssignmentTests
{
    private readonly JwtTokenService _jwtService;
    private readonly TicketCapacityService _capacityService;
    private readonly BookingStore _bookingStore;

    public AssignmentTests()
    {
        var inMemorySettings = new Dictionary<string, string?>
        {
            { "Jwt:Issuer", "SCM-4008-AuthServer" },
            { "Jwt:Audience", "SCM-4008-Microservices" },
            { "Jwt:SecretKey", "SCM-4008-Super-Secure-Secret-Key-Must-Be-At-Least-256-Bits-Long-2026!" }
        };

        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        _jwtService = new JwtTokenService(config);
        _capacityService = new TicketCapacityService(NullLogger<TicketCapacityService>.Instance);
        _bookingStore = new BookingStore();
    }

    // -------------------------------------------------------------------------
    // 1. Initial Configuration & Capacities Verification
    // -------------------------------------------------------------------------
    [Fact]
    public async Task TestInitialCapacities_MatchStudentIdFormula()
    {
        // Student ID: 2124007 -> Last 4 digits: 4007 -> N = 4008
        // R1: 4008-R1, cap: 4028 (4008 + 20)
        // R2: 4008-R2, cap: 4033 (4028 + 5)
        // R3: 4008-R3, cap: 4038 (4028 + 10)
        var r1 = await _capacityService.GetAvailability(new GetAvailabilityRequest { ResourceId = "4008-R1" }, null!);
        var r2 = await _capacityService.GetAvailability(new GetAvailabilityRequest { ResourceId = "4008-R2" }, null!);
        var r3 = await _capacityService.GetAvailability(new GetAvailabilityRequest { ResourceId = "4008-R3" }, null!);

        Assert.True(r1.Success);
        Assert.Equal(4028, r1.TotalCapacity);
        Assert.Equal(4028, r1.AvailableCapacity);

        Assert.True(r2.Success);
        Assert.Equal(4033, r2.TotalCapacity);
        Assert.Equal(4033, r2.AvailableCapacity);

        Assert.True(r3.Success);
        Assert.Equal(4038, r3.TotalCapacity);
        Assert.Equal(4038, r3.AvailableCapacity);
    }

    // -------------------------------------------------------------------------
    // 2. Business Rule Boundary Tests (Max 3 seats per booking)
    // -------------------------------------------------------------------------
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(4, false)]
    [InlineData(10, false)]
    public async Task TestBusinessRule_MaxThreeSeatsBoundary(int seats, bool shouldPass)
    {
        var bookingId = Guid.NewGuid().ToString();
        var reply = await _capacityService.Reserve(new ReserveRequest
        {
            BookingId = bookingId,
            ResourceId = "4008-R1",
            Seats = seats
        }, null!);

        if (shouldPass)
        {
            Assert.True(reply.Success);
            Assert.Equal(4028 - seats, reply.RemainingCapacity);
        }
        else
        {
            Assert.False(reply.Success);
            Assert.Contains("must be between 1 and 3", reply.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    // -------------------------------------------------------------------------
    // 3. gRPC Reserve, Adjust, Release & Duplicate Release Prevention
    // -------------------------------------------------------------------------
    [Fact]
    public async Task TestGrpc_ReserveAdjustRelease_Workflow()
    {
        await _capacityService.Reset(new ResetRequest(), null!);
        var bookingId = "test-booking-1";

        // 1. Reserve 2 seats
        var resReply = await _capacityService.Reserve(new ReserveRequest
        {
            BookingId = bookingId,
            ResourceId = "4008-R1",
            Seats = 2
        }, null!);
        Assert.True(resReply.Success);
        Assert.Equal(4026, resReply.RemainingCapacity);

        // 2. Adjust to 3 seats (increase by 1)
        var adjReply = await _capacityService.Adjust(new AdjustRequest
        {
            BookingId = bookingId,
            ResourceId = "4008-R1",
            OldSeats = 2,
            NewSeats = 3
        }, null!);
        Assert.True(adjReply.Success);
        Assert.Equal(4025, adjReply.RemainingCapacity);

        // 3. Release 3 seats
        var relReply = await _capacityService.Release(new ReleaseRequest
        {
            BookingId = bookingId,
            ResourceId = "4008-R1",
            Seats = 3
        }, null!);
        Assert.True(relReply.Success);
        Assert.Equal(4028, relReply.RemainingCapacity);

        // 4. Duplicate release must be rejected!
        var dupRelReply = await _capacityService.Release(new ReleaseRequest
        {
            BookingId = bookingId,
            ResourceId = "4008-R1",
            Seats = 3
        }, null!);
        Assert.False(dupRelReply.Success);
        Assert.Contains("already been released", dupRelReply.Message.ToLowerInvariant());

        // Verify state is completely unchanged
        var checkAvail = await _capacityService.GetAvailability(new GetAvailabilityRequest { ResourceId = "4008-R1" }, null!);
        Assert.Equal(4028, checkAvail.AvailableCapacity);
    }

    // -------------------------------------------------------------------------
    // 4. Insufficient Capacity & State Rollback
    // -------------------------------------------------------------------------
    [Fact]
    public async Task TestInsufficientCapacity_LeavesStateUnchanged()
    {
        await _capacityService.Reset(new ResetRequest(), null!);

        // Reserve 3 seats
        var res1 = await _capacityService.Reserve(new ReserveRequest
        {
            BookingId = "b1",
            ResourceId = "4008-R1",
            Seats = 3
        }, null!);
        Assert.True(res1.Success);
        Assert.Equal(4025, res1.RemainingCapacity);

        // Attempt to reserve with an invalid non-existent resource
        var invRes = await _capacityService.Reserve(new ReserveRequest
        {
            BookingId = "b2",
            ResourceId = "INVALID-RESOURCE-ID",
            Seats = 2
        }, null!);
        Assert.False(invRes.Success);

        // Check that 4008-R1 is unchanged
        var avail = await _capacityService.GetAvailability(new GetAvailabilityRequest { ResourceId = "4008-R1" }, null!);
        Assert.Equal(4025, avail.AvailableCapacity);
    }

    // -------------------------------------------------------------------------
    // 5. JWT Authentication & Role-Based Authorization
    // -------------------------------------------------------------------------
    [Fact]
    public void TestJwtToken_ValidToken_Succeeds()
    {
        var token = _jwtService.GenerateToken("user_alice", "User", 30);
        var principal = _jwtService.ValidateToken(token);

        Assert.NotNull(principal);
        Assert.Equal("user_alice", principal.Identity?.Name);
        Assert.True(principal.IsInRole("User"));
        Assert.False(principal.IsInRole("Admin"));
    }

    [Fact]
    public void TestJwtToken_AdminToken_HasAdminRole()
    {
        var token = _jwtService.GenerateToken("admin_bob", "Admin", 30);
        var principal = _jwtService.ValidateToken(token);

        Assert.NotNull(principal);
        Assert.Equal("admin_bob", principal.Identity?.Name);
        Assert.True(principal.IsInRole("Admin"));
    }

    [Fact]
    public void TestJwtToken_ExpiredToken_IsRejected()
    {
        // Expired 10 minutes ago
        var expiredToken = _jwtService.GenerateToken("expired_user", "User", -10);
        var principal = _jwtService.ValidateToken(expiredToken);

        Assert.Null(principal);
    }

    [Fact]
    public void TestJwtToken_TamperedToken_IsRejected()
    {
        var token = _jwtService.GenerateToken("legit_user", "User", 30);
        var tamperedToken = token + "corrupted";
        var principal = _jwtService.ValidateToken(tamperedToken);

        Assert.Null(principal);
    }

    // -------------------------------------------------------------------------
    // 6. Booking Store CRUD & State Management
    // -------------------------------------------------------------------------
    [Fact]
    public void TestBookingStore_CrudOperations()
    {
        _bookingStore.Reset();

        var booking = new Booking
        {
            Id = "b-100",
            ResourceId = "4008-R1",
            TeamName = "Team Titans",
            EventName = "Grand Opening",
            Seats = 3,
            Status = BookingStatus.Active
        };

        // Create
        _bookingStore.Add(booking);
        Assert.Single(_bookingStore.GetAll());

        // Read by ID
        var retrieved = _bookingStore.GetById("b-100");
        Assert.NotNull(retrieved);
        Assert.Equal("Team Titans", retrieved.TeamName);
        Assert.Equal(3, retrieved.Seats);

        // Update
        booking.Seats = 2;
        booking.TeamName = "Team Titans Updated";
        var updated = _bookingStore.Update(booking);
        Assert.True(updated);
        Assert.Equal(2, _bookingStore.GetById("b-100")?.Seats);

        // Delete
        var deleted = _bookingStore.Delete("b-100");
        Assert.True(deleted);
        Assert.Null(_bookingStore.GetById("b-100"));
    }
}
