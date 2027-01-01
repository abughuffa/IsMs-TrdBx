using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Application.Features.Tickets.Caching;
using System.ComponentModel.DataAnnotations;



namespace CleanArchitecture.Blazor.Application.Features.Tickets.Commands.Accept;

public class AcceptTicketCommand : ICacheInvalidatorRequest<Result>, IRequirePermission
{
    public string RequiredPermission => Permissions.Tickets.Accept;

    [Display(Name = "Id")] public int Id { get; set; }

     public IEnumerable<string> Tags => TicketCacheKey.Tags;
    //private class Mapping : Profile
    //{
    //    public Mapping()
    //    {
    //        CreateMap<TicketDto, ApproveTicketCommand>(MemberList.None);
    //    }
    //}
}
public class AcceptTicketCommandHandler : IRequestHandler<AcceptTicketCommand, Result>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    public AcceptTicketCommandHandler(
       IApplicationDbContextFactory dbContextFactory
    )
    {
       _dbContextFactory = dbContextFactory;
    }

    // private readonly IApplicationDbContext _context;
    // public AcceptTicketCommandHandler(
    //     IApplicationDbContext context
    // )
    // {
    //     _context = context;
    // }


    public async ValueTask<Result> Handle(AcceptTicketCommand request, CancellationToken cancellationToken)
    {
        await using var _context = await _dbContextFactory.CreateAsync(cancellationToken);

        var ticket = await _context.Tickets.Where(x => x.Id == request.Id).FirstAsync() ?? throw new NotFoundException(AppText.Get("Ticket with id: [{0}] not found.", request.Id));

        if (!(ticket.TicketStatus == TicketStatus.Opened))
        {
            return await Result.FailureAsync(AppText.Get("Ticket Status should be Opened to Accept it."));
        }

        ticket.TicketStatus = TicketStatus.Accepted;
        ticket.TaDate = DateOnly.FromDateTime(DateTime.Now);
        ticket.Note = string.Empty;

        ticket.AddDomainEvent(new TicketUpdatedEvent(ticket));

        var result = await _context.SaveChangesAsync(cancellationToken);

        if (result > 0)
        {
            return await Result.SuccessAsync();
        }
        else
            return await Result.FailureAsync(AppText.Get("Ticket Acceptance Faild!"));

    }
}

