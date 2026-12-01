using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Muvit.Application.Exceptions;
using Muvit.Application.Services;
using Muvit.Domain.Entities;
using Muvit.Domain.ValueObjects;

namespace Muvit.Api.Controllers.Bookings;

[ApiController]
[Route("api/bookings")]
[Authorize]
public sealed class BookingsController : ControllerBase
{
    private readonly BookingService _bookingService;

    public BookingsController(BookingService bookingService)
    {
        _bookingService = bookingService;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<BookingResponse>> RequestMove(RequestMoveRequest request)
    {
        try
        {
            var pickup = request.Pickup.ToAddress();
            var dropoff = request.Dropoff.ToAddress();

            var booking = await _bookingService.RequestMoveAsync(CurrentUserId, pickup, dropoff);

            return CreatedAtAction(nameof(GetById), new { id = booking.Id }, BookingResponse.FromBooking(booking));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("{id:guid}/assign-driver")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AssignDriver(Guid id, AssignDriverRequest request)
    {
        try
        {
            await _bookingService.AssignDriverAsync(id, request.DriverId, new Money(request.AgreedPriceAmount, "ZAR"), CurrentUserId);
            return NoContent();
        }
        catch (BookingNotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
    }

    [HttpPut("{id:guid}/status")]
    [Authorize(Roles = "Driver")]
    public async Task<IActionResult> UpdateStatus(Guid id, UpdateStatusRequest request)
    {
        try
        {
            var booking = await _bookingService.GetByIdAsync(id) ?? throw new BookingNotFoundException(id);

            if (booking.DriverId != CurrentUserId)
                return Forbid();

            await _bookingService.UpdateJobStatusAsync(id, request.NewStatus, CurrentUserId, request.Note);
            return NoContent();
        }
        catch (BookingNotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancelRequest request)
    {
        try
        {
            var booking = await _bookingService.GetByIdAsync(id) ?? throw new BookingNotFoundException(id);

            var isParty = booking.CustomerId == CurrentUserId || booking.DriverId == CurrentUserId;
            if (!isParty && !User.IsInRole("Admin"))
                return Forbid();

            // No ICancellationFeeStrategy exists yet (flagged since M0) — cancellation is always free for now.
            await _bookingService.CancelAsync(id, CurrentUserId, cancellationFee: null, request.Note);
            return NoContent();
        }
        catch (BookingNotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<BookingResponse>> GetById(Guid id)
    {
        var booking = await _bookingService.GetByIdAsync(id);
        if (booking is null)
            return NotFound();

        var isParty = booking.CustomerId == CurrentUserId || booking.DriverId == CurrentUserId;
        if (!isParty && !User.IsInRole("Admin"))
            return Forbid();

        return Ok(BookingResponse.FromBooking(booking));
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<BookingResponse>>> GetMine()
    {
        IReadOnlyList<Booking> bookings = User.IsInRole("Admin")
            ? await _bookingService.GetAllAsync()
            : User.IsInRole("Driver")
                ? await _bookingService.GetByDriverIdAsync(CurrentUserId)
                : await _bookingService.GetByCustomerIdAsync(CurrentUserId);

        return Ok(bookings.Select(BookingResponse.FromBooking).ToList());
    }
}