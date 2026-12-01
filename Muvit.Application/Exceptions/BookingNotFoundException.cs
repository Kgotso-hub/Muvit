namespace Muvit.Application.Exceptions;

public sealed class BookingNotFoundException : Exception
{
    public BookingNotFoundException(Guid bookingId)
        : base($"No booking found with id {bookingId}.")
    {
    }
}