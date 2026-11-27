using System.ComponentModel.DataAnnotations;

namespace Orders.Api.Orders;

public sealed record PlaceOrderRequest(
    [property: Required, EmailAddress, MaxLength(254)] string CustomerEmail,
    [property: Required, MinLength(1), MaxLength(50)] List<PlaceOrderLine> Items);

public sealed record PlaceOrderLine(
    [property: Required, RegularExpression("^[A-Z0-9-]{1,32}$")] string Sku,
    [property: Range(1, 100)] int Quantity);
