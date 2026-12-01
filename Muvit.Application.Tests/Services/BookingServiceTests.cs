using Moq;
using Muvit.Application.Interfaces.Repositories;
using Muvit.Application.Interfaces.Services;
using Muvit.Application.Services;
using Muvit.Domain.Entities;
using Muvit.Domain.Enums;
using Muvit.Domain.ValueObjects;
using Muvit.Application.Exceptions;
using Xunit;

namespace Muvit.Application.Tests.Services;

public class BookingServiceTests
{
    private readonly Mock<IBookingRepository> _bookingRepository = new();
    private readonly Mock<IDistanceCalculator> _distanceCalculator = new();
    private readonly Mock<INotificationService> _notificationService = new();
    private readonly BookingService _sut; //"system under test”

    public BookingServiceTests()
    {
        _sut = new BookingService(_bookingRepository.Object, _distanceCalculator.Object, _notificationService.Object);
    }

    [Fact]
    public async Task RequestMoveAsync_ValidAddresses_CalculatesDistanceAndSavesBooking()
    {
        var customerId = Guid.NewGuid();
        var pickup = CreateAddress(-26.2041m, 28.0473m);
        var dropoff = CreateAddress(-25.7479m, 28.2293m);

        _distanceCalculator
            .Setup(d => d.GetDistanceKmAsync(pickup.Coordinate!, dropoff.Coordinate!))
            .ReturnsAsync(58.3);

        var booking = await _sut.RequestMoveAsync(customerId, pickup, dropoff);

        Assert.Equal(58.3, booking.DistanceKm);
        Assert.Equal(customerId, booking.CustomerId);
        _bookingRepository.Verify(r => r.AddAsync(booking), Times.Once);
        _notificationService.Verify(n => n.NotifyAsync(customerId, "Booking Confirmed", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task RequestMoveAsync_PickupMissingCoordinate_ThrowsAndNeverCallsDistanceCalculator()
    {
        var customerId = Guid.NewGuid();
        var pickup = CreateAddress(coordinate: null);
        var dropoff = CreateAddress(-25.7479m, 28.2293m);

        await Assert.ThrowsAsync<ArgumentException>(() => _sut.RequestMoveAsync(customerId, pickup, dropoff));

        _distanceCalculator.Verify(d => d.GetDistanceKmAsync(It.IsAny<GeoCoordinate>(), It.IsAny<GeoCoordinate>()), Times.Never);
        _bookingRepository.Verify(r => r.AddAsync(It.IsAny<Booking>()), Times.Never);
        _notificationService.Verify(n => n.NotifyAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateJobStatusAsync_ValidTransition_UpdatesStatusAndNotifiesCustomer()
    {
        var customerId = Guid.NewGuid();
        var driverId = Guid.NewGuid();
        var pickup = CreateAddress(-26.2041m, 28.0473m);
        var dropoff = CreateAddress(-25.7479m, 28.2293m);
        var booking = Booking.RequestMove(customerId, pickup, dropoff, 58.3);
        booking.AssignDriver(driverId, new Money(500m, "ZAR"), driverId);

        _bookingRepository.Setup(r => r.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        await _sut.UpdateJobStatusAsync(booking.Id, BookingStatus.EnRoute, driverId);

        Assert.Equal(BookingStatus.EnRoute, booking.Status);
        _bookingRepository.Verify(r => r.UpdateAsync(booking), Times.Once);
        _notificationService.Verify(n => n.NotifyAsync(customerId, "Booking Status Updated", It.IsAny<string>()), Times.Once);
    }

    private static Address CreateAddress(decimal lat, decimal lon) =>
        new("123 Main Street", "Johannesburg", "South Africa",
            stateProvince: "Gauteng", postalCode: "2000", coordinate: new GeoCoordinate(lat, lon));

    private static Address CreateAddress(GeoCoordinate? coordinate) =>
        new("123 Main Street", "Johannesburg", "South Africa",
            stateProvince: "Gauteng", postalCode: "2000", coordinate: coordinate);

        [Fact]
    public async Task UpdateJobStatusAsync_BookingNotFound_ThrowsBookingNotFoundAndNeverSaves()
    {
        var bookingId = Guid.NewGuid();
        _bookingRepository.Setup(r => r.GetByIdAsync(bookingId)).ReturnsAsync((Booking?)null);

        await Assert.ThrowsAsync<BookingNotFoundException>(() =>
            _sut.UpdateJobStatusAsync(bookingId, BookingStatus.EnRoute, Guid.NewGuid()));

        _bookingRepository.Verify(r => r.UpdateAsync(It.IsAny<Booking>()), Times.Never);
    }

    [Fact]
    public async Task AssignDriverAsync_ExistingBooking_AssignsDriverAndSaves()
    {
        var pickup = CreateAddress(-26.2041m, 28.0473m);
        var dropoff = CreateAddress(-25.7479m, 28.2293m);
        var booking = Booking.RequestMove(Guid.NewGuid(), pickup, dropoff, 58.3);
        var driverId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var agreedPrice = new Money(500m, "ZAR");

        _bookingRepository.Setup(r => r.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        await _sut.AssignDriverAsync(booking.Id, driverId, agreedPrice, adminId);

        Assert.Equal(BookingStatus.Accepted, booking.Status);
        Assert.Equal(driverId, booking.DriverId);
        Assert.Equal(agreedPrice, booking.AgreedPrice);
        _bookingRepository.Verify(r => r.UpdateAsync(booking), Times.Once);
    }

    [Fact]
    public async Task AssignDriverAsync_BookingNotFound_ThrowsBookingNotFoundAndNeverSaves()
    {
        var bookingId = Guid.NewGuid();
        _bookingRepository.Setup(r => r.GetByIdAsync(bookingId)).ReturnsAsync((Booking?)null);

        await Assert.ThrowsAsync<BookingNotFoundException>(() =>
            _sut.AssignDriverAsync(bookingId, Guid.NewGuid(), new Money(500m, "ZAR"), Guid.NewGuid()));

        _bookingRepository.Verify(r => r.UpdateAsync(It.IsAny<Booking>()), Times.Never);
    }

    [Fact]
    public async Task CancelAsync_BeforeDriverAssigned_IsFreeRegardlessOfSuppliedFee()
    {
        var pickup = CreateAddress(-26.2041m, 28.0473m);
        var dropoff = CreateAddress(-25.7479m, 28.2293m);
        var booking = Booking.RequestMove(Guid.NewGuid(), pickup, dropoff, 58.3);

        _bookingRepository.Setup(r => r.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        var fee = await _sut.CancelAsync(booking.Id, booking.CustomerId, new Money(100m, "ZAR"));

        Assert.Null(fee);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        _bookingRepository.Verify(r => r.UpdateAsync(booking), Times.Once);
    }

    [Fact]
    public async Task CancelAsync_AfterDriverAssigned_ReturnsSuppliedFee()
    {
        var pickup = CreateAddress(-26.2041m, 28.0473m);
        var dropoff = CreateAddress(-25.7479m, 28.2293m);
        var booking = Booking.RequestMove(Guid.NewGuid(), pickup, dropoff, 58.3);
        var driverId = Guid.NewGuid();
        booking.AssignDriver(driverId, new Money(500m, "ZAR"), driverId);
        var cancellationFee = new Money(150m, "ZAR");

        _bookingRepository.Setup(r => r.GetByIdAsync(booking.Id)).ReturnsAsync(booking);

        var fee = await _sut.CancelAsync(booking.Id, booking.CustomerId, cancellationFee);

        Assert.Equal(cancellationFee, fee);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        _bookingRepository.Verify(r => r.UpdateAsync(booking), Times.Once);
    }

    [Fact]
    public async Task CancelAsync_BookingNotFound_ThrowsBookingNotFoundAndNeverSaves()
    {
        var bookingId = Guid.NewGuid();
        _bookingRepository.Setup(r => r.GetByIdAsync(bookingId)).ReturnsAsync((Booking?)null);

        await Assert.ThrowsAsync<BookingNotFoundException>(() =>
            _sut.CancelAsync(bookingId, Guid.NewGuid(), null));

        _bookingRepository.Verify(r => r.UpdateAsync(It.IsAny<Booking>()), Times.Never);
    }
}