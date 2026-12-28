
// using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Online.LibyanaSimCards.Caching;
// using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Online.LibyanaSimCards.DTOs;
// using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Online.LibyanaSimCards.Specifications;

// namespace CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Online.LibyanaSimCards.Queries.Pagination;

// public class LibyanaSimCardsWithPaginationQuery : LibyanaSimCardAdvancedFilter, ICacheableRequest<PaginatedData<LibyanaSimCardDto>>
// {
//     public IEnumerable<string>? Tags => LibyanaSimCardCacheKey.Tags;
//     public LibyanaSimCardAdvancedSpecification Specification => new(this);
//     public string CacheKey => LibyanaSimCardCacheKey.GetPaginationCacheKey($"{this}");
//     public override string ToString()
//     {
//         return $"Listview:{ListView}, Search:{Keyword}, SortDirection:{SortDirection}, OrderBy:{OrderBy}, {PageNumber}, {PageSize}";
//     }
// }

// public class LibyanaSimCardsWithPaginationQueryHandler :
//          IRequestHandler<LibyanaSimCardsWithPaginationQuery, PaginatedData<LibyanaSimCardDto>>
// {
//            private readonly IApplicationDbContextFactory _dbContextFactory;
//         private readonly TypeAdapterConfig _typeAdapterConfig;
//         public LibyanaSimCardsWithPaginationQueryHandler(
//             TypeAdapterConfig typeAdapterConfig,
//             IApplicationDbContextFactory dbContextFactory)
//         {
//             _typeAdapterConfig = typeAdapterConfig;
//             _dbContextFactory = dbContextFactory;
//         }
//     public async ValueTask<PaginatedData<LibyanaSimCardDto>> Handle(LibyanaSimCardsWithPaginationQuery request, CancellationToken cancellationToken)
//     {
//          await using var _context = await _dbContextFactory.CreateAsync(cancellationToken);

//         switch (request.ListView)
//         {
//             case LibyanaSimCardListView.All:
//                 {
//                     var data = await _context.LibyanaSimCards.OrderBy($"{request.OrderBy} {request.SortDirection}")
//                                    .ProjectToPaginatedDataAsync<LibyanaSimCard, LibyanaSimCardDto>(request.Specification, request.PageNumber, request.PageSize, _typeAdapterConfig, cancellationToken);
//                     return data;
//                 }
//             case LibyanaSimCardListView.SimCardsNotExistOnTrdBx:
//                 {
//                     var tSimCards = await _context.TrackingUnits.Select(o => o.SimCard.SimCardNo).ToListAsync(cancellationToken);

//                     var data = await _context.LibyanaSimCards.Where(o => !tSimCards.Contains(o.SimCardNo))
//                         .OrderBy($"{request.OrderBy} {request.SortDirection}")
//                .ProjectToPaginatedDataAsync<LibyanaSimCard, LibyanaSimCardDto>(request.Specification, request.PageNumber, request.PageSize, _typeAdapterConfig, cancellationToken);
//                     return data;

//                 }
//             case LibyanaSimCardListView.SimCardsNotExistOnWialon:
//                 {
//                     var wSimCards = await _context.WialonUnits.Select(o => o.SimCardNo).ToListAsync(cancellationToken);

//                     var data = await _context.LibyanaSimCards.Where(o => !wSimCards.Contains(o.SimCardNo))
//                         .OrderBy($"{request.OrderBy} {request.SortDirection}")
//                .ProjectToPaginatedDataAsync<LibyanaSimCard, LibyanaSimCardDto>(request.Specification, request.PageNumber, request.PageSize, _typeAdapterConfig, cancellationToken);
//                     return data;

//                 }
//             default:
//                 {
//                     return null;
//                 }
//         }
//     }
// }