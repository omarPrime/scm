using System.Collections.Concurrent;
using Grpc.Core;
using SCM4008.Grpc;

namespace ServiceB.Services;

/// <summary>
/// gRPC service implementation for ticket capacity management.
/// Owns the in-memory ticket inventory for all three resources.
/// All mutable operations are protected with per-resource locks to guarantee atomicity.
/// </summary>
public class TicketCapacityService : TicketCapacity.TicketCapacityBase
{
    // -------------------------------------------------------------------------
    // Resource definitions – initial / total capacities
    // -------------------------------------------------------------------------
    private static readonly IReadOnlyDictionary<string, int> InitialCapacities =
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            { "4008-R1", 4028 },
            { "4008-R2", 4033 },
            { "4008-R3", 4038 },
        };

    // -------------------------------------------------------------------------
    // In-memory state
    // -------------------------------------------------------------------------

    /// <summary>Current available (unreserved) seats per resource.</summary>
    private readonly ConcurrentDictionary<string, int> _available =
        new(StringComparer.Ordinal);

    /// <summary>
    /// Per-resource lock objects – used to guarantee atomicity of reserve/adjust/release.
    /// </summary>
    private readonly ConcurrentDictionary<string, object> _resourceLocks =
        new(StringComparer.Ordinal);

    /// <summary>
    /// Tracks booking IDs that have already been released, per resource.
    /// Prevents duplicate-release double-crediting.
    /// </summary>
    private readonly ConcurrentDictionary<string, HashSet<string>> _releasedBookings =
        new(StringComparer.Ordinal);

    private readonly ILogger<TicketCapacityService> _logger;

    public TicketCapacityService(ILogger<TicketCapacityService> logger)
    {
        _logger = logger;
        InitializeState();
    }

    // =========================================================================
    // Initialization / Reset helpers
    // =========================================================================

    private void InitializeState()
    {
        foreach (var (resourceId, capacity) in InitialCapacities)
        {
            _available[resourceId] = capacity;
            _resourceLocks[resourceId] = new object();
            _releasedBookings[resourceId] = new HashSet<string>(StringComparer.Ordinal);
        }
    }

    /// <summary>Returns the lock object for a resource, or null if the resource is unknown.</summary>
    private object? GetLock(string resourceId) =>
        _resourceLocks.TryGetValue(resourceId, out var lockObj) ? lockObj : null;

    // =========================================================================
    // RPC: GetAvailability
    // =========================================================================

    public override Task<AvailabilityReply> GetAvailability(
        GetAvailabilityRequest request, ServerCallContext context)
    {
        var resourceId = request.ResourceId;

        if (!InitialCapacities.TryGetValue(resourceId, out var total))
        {
            _logger.LogWarning("GetAvailability: unknown resource '{ResourceId}'", resourceId);
            return Task.FromResult(new AvailabilityReply
            {
                Success    = false,
                Message    = $"Resource '{resourceId}' not found.",
                ResourceId = resourceId,
            });
        }

        // No lock needed for a single atomic read of an int stored in ConcurrentDictionary
        var available = _available[resourceId];
        var reserved  = total - available;

        _logger.LogInformation(
            "GetAvailability: {ResourceId} total={Total} available={Available} reserved={Reserved}",
            resourceId, total, available, reserved);

        return Task.FromResult(new AvailabilityReply
        {
            Success            = true,
            Message            = "OK",
            ResourceId         = resourceId,
            TotalCapacity      = total,
            AvailableCapacity  = available,
            ReservedCapacity   = reserved,
        });
    }

    // =========================================================================
    // RPC: Reserve
    // =========================================================================

    public override Task<OperationReply> Reserve(
        ReserveRequest request, ServerCallContext context)
    {
        var resourceId = request.ResourceId;
        var seats      = request.Seats;
        var bookingId  = request.BookingId;

        // Validate resource
        if (!InitialCapacities.ContainsKey(resourceId))
        {
            _logger.LogWarning("Reserve: unknown resource '{ResourceId}'", resourceId);
            return Task.FromResult(Fail($"Resource '{resourceId}' not found."));
        }

        // Business rule: 1–3 seats per booking
        if (seats < 1 || seats > 3)
        {
            _logger.LogWarning(
                "Reserve: invalid seats={Seats} for booking '{BookingId}'", seats, bookingId);
            return Task.FromResult(Fail($"Seat count must be between 1 and 3 (requested: {seats})."));
        }

        var lockObj = GetLock(resourceId)!;
        lock (lockObj)
        {
            var current = _available[resourceId];
            if (current < seats)
            {
                _logger.LogWarning(
                    "Reserve: insufficient capacity on '{ResourceId}' (available={Available}, requested={Seats})",
                    resourceId, current, seats);
                return Task.FromResult(Fail(
                    $"Insufficient capacity on '{resourceId}': available={current}, requested={seats}."));
            }

            _available[resourceId] = current - seats;
            var remaining = _available[resourceId];

            _logger.LogInformation(
                "Reserve: booking '{BookingId}' reserved {Seats} seat(s) on '{ResourceId}', remaining={Remaining}",
                bookingId, seats, resourceId, remaining);

            return Task.FromResult(new OperationReply
            {
                Success            = true,
                Message            = $"Reserved {seats} seat(s) for booking '{bookingId}' on '{resourceId}'.",
                RemainingCapacity  = remaining,
            });
        }
    }

    // =========================================================================
    // RPC: Adjust
    // =========================================================================

    public override Task<OperationReply> Adjust(
        AdjustRequest request, ServerCallContext context)
    {
        var resourceId = request.ResourceId;
        var oldSeats   = request.OldSeats;
        var newSeats   = request.NewSeats;
        var bookingId  = request.BookingId;

        // Validate resource
        if (!InitialCapacities.ContainsKey(resourceId))
        {
            _logger.LogWarning("Adjust: unknown resource '{ResourceId}'", resourceId);
            return Task.FromResult(Fail($"Resource '{resourceId}' not found."));
        }

        // Validate both seat counts are within the 1–3 rule
        if (oldSeats < 1 || oldSeats > 3)
        {
            return Task.FromResult(Fail(
                $"old_seats must be between 1 and 3 (received: {oldSeats})."));
        }
        if (newSeats < 1 || newSeats > 3)
        {
            return Task.FromResult(Fail(
                $"new_seats must be between 1 and 3 (received: {newSeats})."));
        }

        // delta > 0 means more seats needed; delta < 0 means seats freed
        var delta = newSeats - oldSeats;

        var lockObj = GetLock(resourceId)!;
        lock (lockObj)
        {
            var current = _available[resourceId];

            // If we need more seats, check there is enough room
            if (delta > 0 && current < delta)
            {
                _logger.LogWarning(
                    "Adjust: insufficient capacity on '{ResourceId}' for delta={Delta} (available={Available})",
                    resourceId, delta, current);
                return Task.FromResult(Fail(
                    $"Insufficient capacity on '{resourceId}' to increase by {delta} " +
                    $"(available={current})."));
            }

            var updated = current - delta; // subtract delta (freeing seats makes delta negative → adds back)

            // Sanity check – should never go below 0 or above total
            var total = InitialCapacities[resourceId];
            if (updated < 0 || updated > total)
            {
                _logger.LogError(
                    "Adjust: post-delta value {Updated} out of bounds [0,{Total}] for '{ResourceId}'; rolling back.",
                    updated, total, resourceId);
                return Task.FromResult(Fail(
                    $"Adjustment would put capacity out of valid range on '{resourceId}'. Operation rolled back."));
            }

            _available[resourceId] = updated;

            _logger.LogInformation(
                "Adjust: booking '{BookingId}' on '{ResourceId}' changed {OldSeats}→{NewSeats} seats, remaining={Remaining}",
                bookingId, resourceId, oldSeats, newSeats, updated);

            return Task.FromResult(new OperationReply
            {
                Success            = true,
                Message            = $"Adjusted booking '{bookingId}' on '{resourceId}' from {oldSeats} to {newSeats} seat(s).",
                RemainingCapacity  = updated,
            });
        }
    }

    // =========================================================================
    // RPC: Release
    // =========================================================================

    public override Task<OperationReply> Release(
        ReleaseRequest request, ServerCallContext context)
    {
        var resourceId = request.ResourceId;
        var seats      = request.Seats;
        var bookingId  = request.BookingId;

        // Validate resource
        if (!InitialCapacities.ContainsKey(resourceId))
        {
            _logger.LogWarning("Release: unknown resource '{ResourceId}'", resourceId);
            return Task.FromResult(Fail($"Resource '{resourceId}' not found."));
        }

        var lockObj = GetLock(resourceId)!;
        lock (lockObj)
        {
            var released = _releasedBookings[resourceId];

            // Duplicate-release guard
            if (released.Contains(bookingId))
            {
                _logger.LogWarning(
                    "Release: booking '{BookingId}' already released on '{ResourceId}'",
                    bookingId, resourceId);
                return Task.FromResult(Fail(
                    $"Booking '{bookingId}' has already been released on '{resourceId}'."));
            }

            var current = _available[resourceId];
            var total   = InitialCapacities[resourceId];
            var updated = current + seats;

            // Sanity: do not exceed total capacity
            if (updated > total)
            {
                _logger.LogError(
                    "Release: returning {Seats} seats for '{BookingId}' on '{ResourceId}' would exceed total capacity ({Total}). Clamping.",
                    seats, bookingId, resourceId, total);
                updated = total;
            }

            _available[resourceId] = updated;
            released.Add(bookingId);

            _logger.LogInformation(
                "Release: booking '{BookingId}' released {Seats} seat(s) on '{ResourceId}', remaining={Remaining}",
                bookingId, seats, resourceId, updated);

            return Task.FromResult(new OperationReply
            {
                Success            = true,
                Message            = $"Released {seats} seat(s) for booking '{bookingId}' on '{resourceId}'.",
                RemainingCapacity  = updated,
            });
        }
    }

    // =========================================================================
    // RPC: Reset
    // =========================================================================

    public override Task<OperationReply> Reset(
        ResetRequest request, ServerCallContext context)
    {
        _logger.LogInformation("Reset: restoring all resources to initial capacities.");

        // Lock every resource in a consistent order to avoid deadlocks
        var orderedResources = InitialCapacities.Keys.OrderBy(k => k).ToList();

        // Acquire all locks before modifying state
        var locks = orderedResources.Select(r => GetLock(r)!).ToArray();

        // Nested locking in sorted order
        ResetWithLocks(locks, 0, orderedResources);

        return Task.FromResult(new OperationReply
        {
            Success            = true,
            Message            = "All resources have been reset to their initial capacities.",
            RemainingCapacity  = 0, // not meaningful for a global reset
        });
    }

    private void ResetWithLocks(object[] locks, int index, List<string> resources)
    {
        if (index == locks.Length)
        {
            // All locks held – perform the actual reset
            foreach (var resourceId in resources)
            {
                _available[resourceId] = InitialCapacities[resourceId];
                _releasedBookings[resourceId].Clear();
            }
            return;
        }

        lock (locks[index])
        {
            ResetWithLocks(locks, index + 1, resources);
        }
    }

    // =========================================================================
    // RPC: ListResources
    // =========================================================================

    public override Task<ListResourcesReply> ListResources(
        ListResourcesRequest request, ServerCallContext context)
    {
        var reply = new ListResourcesReply();

        foreach (var (resourceId, total) in InitialCapacities)
        {
            var available = _available[resourceId];
            reply.Resources.Add(new ResourceInfo
            {
                ResourceId        = resourceId,
                TotalCapacity     = total,
                AvailableCapacity = available,
            });
        }

        _logger.LogInformation("ListResources: returned {Count} resources.", reply.Resources.Count);
        return Task.FromResult(reply);
    }

    // =========================================================================
    // Helpers
    // =========================================================================

    private static OperationReply Fail(string message) => new()
    {
        Success            = false,
        Message            = message,
        RemainingCapacity  = -1,
    };
}
