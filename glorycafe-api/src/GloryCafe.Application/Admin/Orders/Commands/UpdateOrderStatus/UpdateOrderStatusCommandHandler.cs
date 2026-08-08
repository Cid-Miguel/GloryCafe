using GloryCafe.Application.Common.Exceptions;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Entities;
using MediatR;

namespace GloryCafe.Application.Admin.Orders.Commands.UpdateOrderStatus;

public class UpdateOrderStatusCommandHandler : IRequestHandler<UpdateOrderStatusCommand>
{
    private readonly IApplicationDbContext _db;

    public UpdateOrderStatusCommandHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task Handle(UpdateOrderStatusCommand request, CancellationToken cancellationToken)
    {
        var order = await _db.Orders.FindAsync(new object[] { request.Id }, cancellationToken);
        if (order is null)
            throw new NotFoundException(nameof(Order), request.Id);

        // The lifecycle itself lives on the entity now; this handler only
        // translates a domain rule into the transport's vocabulary.
        try
        {
            order.TransitionTo(request.NewStatus);
        }
        catch (InvalidOrderTransitionException ex)
        {
            throw new ConflictException(ex.Message);
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}
