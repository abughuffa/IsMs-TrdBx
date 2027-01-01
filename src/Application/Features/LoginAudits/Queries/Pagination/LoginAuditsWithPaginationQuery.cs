using CleanArchitecture.Blazor.Application.Features.LoginAudits.DTOs;
using CleanArchitecture.Blazor.Application.Features.LoginAudits.Specifications;

namespace CleanArchitecture.Blazor.Application.Features.LoginAudits.Queries.Pagination;

/// <summary>Not cached: every sign-in adds a row.</summary>
public class LoginAuditsWithPaginationQuery : LoginAuditAdvancedFilter, IRequest<PaginatedData<LoginAuditDto>>, IRequirePermission
{
    public string RequiredPermission => Permissions.LoginAudits.View;
}

public class LoginAuditsWithPaginationQueryHandler(
    IApplicationDbContextFactory dbContextFactory,
    TypeAdapterConfig typeAdapterConfig)
    : IRequestHandler<LoginAuditsWithPaginationQuery, PaginatedData<LoginAuditDto>>
{
    public async ValueTask<PaginatedData<LoginAuditDto>> Handle(LoginAuditsWithPaginationQuery request,
        CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateAsync(cancellationToken);
        return await db.LoginAudits.OrderBy($"{request.OrderBy} {request.SortDirection}")
            .ProjectToPaginatedDataAsync<LoginAudit, LoginAuditDto>(new LoginAuditAdvancedSpecification(request),
                request.PageNumber, request.PageSize, typeAdapterConfig, cancellationToken);
    }
}
