namespace CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup.Commands.Restore;

/// <summary>
/// Restores a backup. A safety backup of the current database is taken first; the data is its file name.
/// On failure the database keeps its current data and the error says why.
/// </summary>
public record RestoreBackupCommand(string BackupName) : IRequest<Result<string>>;

public class RestoreBackupCommandValidator : AbstractValidator<RestoreBackupCommand>
{
    public RestoreBackupCommandValidator()
    {
        RuleFor(v => v.BackupName).NotEmpty().WithMessage(_ => AppText.Get("Choose a backup to restore."));
    }
}

public class RestoreBackupCommandHandler : IRequestHandler<RestoreBackupCommand, Result<string>>
{
    private readonly IBackupRestoreService _service;
    private readonly IPermissionService _permissionService;

    public RestoreBackupCommandHandler(IBackupRestoreService service, IPermissionService permissionService)
    {
        _service = service;
        _permissionService = permissionService;
    }

    public async ValueTask<Result<string>> Handle(RestoreBackupCommand request, CancellationToken cancellationToken)
    {
        if (!await _permissionService.HasPermissionAsync(Permissions.RestoreBackup.Restore))
            return await Result<string>.FailureAsync(AppText.Get("You do not have permission to restore backups."));

        try
        {
            var safetyBackup = await _service.RestoreBackupAsync(request.BackupName);
            return await Result<string>.SuccessAsync(safetyBackup);
        }
        catch (Exception ex)
        {
            return await Result<string>.FailureAsync(ex.Message);
        }
    }
}
