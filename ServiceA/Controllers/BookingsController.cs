using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ServiceA.Models;
using ServiceA.Services;

namespace ServiceA.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize] // Requires valid JWT by default
public class BookingsController : ControllerBase
{
    private const int MaxSeatsPerBooking = 3; // Business rule for ID 2124007 (N=4008)
    private readonly BookingStore _store;
    private readonly GrpcCapacityClient _grpcClient;
    private readonly BookingWebSocketManager _wsManager;
    private readonly ILogger<BookingsController> _logger;

    public BookingsController(
        BookingStore store,
        GrpcCapacityClient grpcClient,
        BookingWebSocketManager wsManager,
        ILogger<BookingsController> logger)
    {
        _store = store;
        _grpcClient = grpcClient;
        _wsManager = wsManager;
        _logger = logger;
    }

    /// <summary>
    /// List all bookings.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<Booking>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetAll()
    {
        return Ok(_store.GetAll());
    }

    /// <summary>
    /// Get a booking by its ID.
    /// </summary>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(Booking), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetById(string id)
    {
        var booking = _store.GetById(id);
        if (booking == null)
        {
            return NotFound(new { error = $"Booking with ID '{id}' not found." });
        }
        return Ok(booking);
    }

    /// <summary>
    /// Create a new booking (Reserve ticket capacity).
    /// Enforces business rule: maximum 3 seats per booking.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(Booking), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Create([FromBody] CreateBookingRequest request)
    {
        if (request == null)
            return BadRequest(new { error = "Request body cannot be null." });

        if (string.IsNullOrWhiteSpace(request.ResourceId))
            return BadRequest(new { error = "ResourceId is required (e.g. 4008-R1, 4008-R2, 4008-R3)." });

        if (string.IsNullOrWhiteSpace(request.TeamName))
            return BadRequest(new { error = "TeamName is required." });

        // Business rule validation: Reserve no more than 3 seats per booking
        if (request.Seats <= 0)
            return BadRequest(new { error = "Seats must be greater than zero." });

        if (request.Seats > MaxSeatsPerBooking)
        {
            return BadRequest(new
            {
                error = $"Business rule violation: cannot reserve more than {MaxSeatsPerBooking} seats per booking. Requested: {request.Seats}."
            });
        }

        var bookingId = Guid.NewGuid().ToString();

        // Call Service B via gRPC to reserve capacity
        SCM4008.Grpc.OperationReply reply;
        try
        {
            reply = await _grpcClient.ReserveAsync(bookingId, request.ResourceId, request.Seats);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "gRPC Service B failure during Reserve for resource {ResourceId}", request.ResourceId);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                error = "Capacity service unavailable. Transaction aborted.",
                details = ex.Message
            });
        }

        if (!reply.Success)
        {
            return BadRequest(new
            {
                error = reply.Message,
                remainingCapacity = reply.RemainingCapacity
            });
        }

        // Commit transaction locally in Service A
        var booking = new Booking
        {
            Id = bookingId,
            ResourceId = request.ResourceId,
            TeamName = request.TeamName,
            EventName = request.EventName,
            Seats = request.Seats,
            Status = BookingStatus.Active,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _store.Add(booking);

        // Notify WebSocket subscribers
        await _wsManager.NotifyAsync(request.ResourceId, new NotificationEvent
        {
            TransactionId = booking.Id,
            ResourceId = request.ResourceId,
            EventType = "CREATED",
            RemainingCapacity = reply.RemainingCapacity
        });

        return CreatedAtAction(nameof(GetById), new { id = booking.Id }, booking);
    }

    /// <summary>
    /// Update an existing booking (Admin only).
    /// Adjusts capacity via Service B gRPC and enforces the business rule limit.
    /// </summary>
    [HttpPut("{id}")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(typeof(Booking), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateBookingRequest request)
    {
        if (request == null)
            return BadRequest(new { error = "Request body cannot be null." });

        var booking = _store.GetById(id);
        if (booking == null)
            return NotFound(new { error = $"Booking with ID '{id}' not found." });

        if (booking.Status == BookingStatus.Cancelled)
            return BadRequest(new { error = "Cannot update a cancelled booking." });

        if (request.Seats <= 0)
            return BadRequest(new { error = "Seats must be greater than zero." });

        if (request.Seats > MaxSeatsPerBooking)
        {
            return BadRequest(new
            {
                error = $"Business rule violation: cannot reserve more than {MaxSeatsPerBooking} seats per booking. Requested: {request.Seats}."
            });
        }

        int oldSeats = booking.Seats;
        int newSeats = request.Seats;

        if (oldSeats != newSeats)
        {
            SCM4008.Grpc.OperationReply reply;
            try
            {
                reply = await _grpcClient.AdjustAsync(booking.Id, booking.ResourceId, oldSeats, newSeats);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "gRPC Service B failure during Adjust for booking {BookingId}", id);
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    error = "Capacity service unavailable. Update aborted.",
                    details = ex.Message
                });
            }

            if (!reply.Success)
            {
                return BadRequest(new
                {
                    error = reply.Message,
                    remainingCapacity = reply.RemainingCapacity
                });
            }

            booking.Seats = newSeats;

            // Notify WebSocket subscribers
            await _wsManager.NotifyAsync(booking.ResourceId, new NotificationEvent
            {
                TransactionId = booking.Id,
                ResourceId = booking.ResourceId,
                EventType = "UPDATED",
                RemainingCapacity = reply.RemainingCapacity
            });
        }

        if (!string.IsNullOrWhiteSpace(request.TeamName)) booking.TeamName = request.TeamName;
        if (!string.IsNullOrWhiteSpace(request.EventName)) booking.EventName = request.EventName;
        _store.Update(booking);

        return Ok(booking);
    }

    /// <summary>
    /// Cancel/Delete a booking (Admin only).
    /// Releases reserved ticket capacity back to Service B.
    /// </summary>
    [HttpDelete("{id}")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Delete(string id)
    {
        var booking = _store.GetById(id);
        if (booking == null)
            return NotFound(new { error = $"Booking with ID '{id}' not found." });

        if (booking.Status == BookingStatus.Cancelled)
            return BadRequest(new { error = $"Booking '{id}' is already cancelled." });

        SCM4008.Grpc.OperationReply reply;
        try
        {
            reply = await _grpcClient.ReleaseAsync(booking.Id, booking.ResourceId, booking.Seats);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "gRPC Service B failure during Release for booking {BookingId}", id);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                error = "Capacity service unavailable. Cancellation aborted.",
                details = ex.Message
            });
        }

        if (!reply.Success)
        {
            return BadRequest(new { error = reply.Message });
        }

        booking.Status = BookingStatus.Cancelled;
        _store.Update(booking);

        // Notify WebSocket subscribers
        await _wsManager.NotifyAsync(booking.ResourceId, new NotificationEvent
        {
            TransactionId = booking.Id,
            ResourceId = booking.ResourceId,
            EventType = "CANCELLED",
            RemainingCapacity = reply.RemainingCapacity
        });

        return Ok(new
        {
            message = $"Booking '{id}' cancelled successfully. {booking.Seats} seats released.",
            remainingCapacity = reply.RemainingCapacity
        });
    }

    /// <summary>
    /// Reset all transactions and capacity to initial state.
    /// </summary>
    [HttpPost("reset")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reset()
    {
        _store.Reset();
        try
        {
            await _grpcClient.ResetAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to reset Service B during reset endpoint call.");
        }

        return Ok(new { message = "All bookings and capacity have been reset to initial state." });
    }

    /// <summary>
    /// Query current availability directly via gRPC call to Service B.
    /// </summary>
    [HttpGet("availability/{resourceId}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAvailability(string resourceId)
    {
        try
        {
            var reply = await _grpcClient.GetAvailabilityAsync(resourceId);
            if (!reply.Success)
                return NotFound(new { error = reply.Message });

            return Ok(new
            {
                resourceId = reply.ResourceId,
                totalCapacity = reply.TotalCapacity,
                availableCapacity = reply.AvailableCapacity,
                reservedCapacity = reply.ReservedCapacity
            });
        }
        catch (Exception ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                error = "Failed to query Service B availability.",
                details = ex.Message
            });
        }
    }
}
