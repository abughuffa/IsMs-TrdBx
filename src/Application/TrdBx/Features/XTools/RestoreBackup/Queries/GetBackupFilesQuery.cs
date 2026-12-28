using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup.Queries;

public record GetBackupsQuery : IRequest<Result<List<RestoreBackupFileDto>>>;

public class GetBackupsQueryHandler : IRequestHandler<GetBackupsQuery, Result<List<RestoreBackupFileDto>>>
{
    private readonly IBackupRestoreService _service;
    private readonly IPermissionService _permissionService;

    public GetBackupsQueryHandler(IBackupRestoreService service, IPermissionService permissionService)
    {
        _service = service;
        _permissionService = permissionService;
    }

    public async ValueTask<Result<List<RestoreBackupFileDto>>> Handle(GetBackupsQuery request, CancellationToken cancellationToken)
    {
        if (!await _permissionService.HasPermissionAsync(Permissions.RestoreBackup.View))
            return Result<List<RestoreBackupFileDto>>.Failure(AppText.Get("You do not have permission to view backups."));

        var backups = await _service.GetBackupsAsync();
        return Result<List<RestoreBackupFileDto>>.Success(backups);
    }
}
