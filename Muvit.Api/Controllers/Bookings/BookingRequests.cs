using Muvit.Domain.Entities;
using Muvit.Domain.Enums;
using Muvit.Domain.ValueObjects;

namespace Muvit.Api.Controllers.Bookings;

public sealed record AddressDto(
    string Line1,
    string City,
    string Country,
    string? Line2 = null,
    string? StateProvince = null,
    string? PostalCode = null,
    decimal? Latitude = null,
    decimal? Longitude = null)
{
    public Address ToAddress()
    {
        GeoCoordinate? coordinate = Latitude.HasValue && Longitude.HasValue
            ? new GeoCoordinate(Latitude.Value, Longitude.Value)
            : null;

        return new Address(Line1, City, Country, Line2, StateProvince, PostalCode, coordinate);
    }

    public static AddressDto FromAddress(Address address) => new(
        address.Line1, address.City, address.Country, address.Line2, address.StateProvince, address.PostalCode,
        address.Coordinate?.Latitude, address.Coordinate?.Longitude);
}

public sealed record RequestMoveRequest(AddressDto Pickup, AddressDto Dropoff);

public sealed record AssignDriverRequest(Guid DriverId, decimal AgreedPriceAmount);

public sealed record UpdateStatusRequest(BookingStatus NewStatus, string? Note = null);

public sealed record CancelRequest(string? Note = null);

public sealed record BookingResponse(
    Guid Id,
    Guid CustomerId,
    Guid? DriverId,
    AddressDto Pickup,
    AddressDto Dropoff,
    double DistanceKm,
    decimal? AgreedPriceAmount,
    string? AgreedPriceCurrency,
    BookingStatus Status,
    DateTime RequestedAt,
    DateTime? AcceptedAt,
    DateTime? CompletedAt,
    DateTime? CancelledAt)
{
    public static BookingResponse FromBooking(Booking booking) => new(
        booking.Id,
        booking.CustomerId,
        booking.DriverId,
        AddressDto.FromAddress(booking.PickupAddress),
        AddressDto.FromAddress(booking.DropoffAddress),
        booking.DistanceKm,
        booking.AgreedPrice?.Amount,
        booking.AgreedPrice?.Currency,
        booking.Status,
        booking.RequestedAt,
        booking.AcceptedAt,
        booking.CompletedAt,
        booking.CancelledAt);
}