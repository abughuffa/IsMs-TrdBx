namespace CleanArchitecture.Blazor.Domain;

/// <summary>
/// The properties of a Wialon unit (avl_unit) that the local database keeps in sync.
/// Read with data flags 1 (base) + 4 (billing) + 256 (advanced properties).
/// See https://sdk.wialon.com/wiki/en/local/remoteapi2404/apiref/format/unit
/// </summary>
public class WialonUnitInfo
{
    /// <summary>Unit id ("id")</summary>
    public long Id { get; set; }

    /// <summary>Unit name ("nm")</summary>
    public string? Name { get; set; }

    /// <summary>Unique id of the device, e.g. IMEI or serial number ("uid")</summary>
    public string? UniqueId { get; set; }

    /// <summary>Device (hardware) type id ("hw")</summary>
    public long HwTypeId { get; set; }

    /// <summary>Phone number of the SIM card ("ph")</summary>
    public string? Phone { get; set; }

    /// <summary>True when the unit is activated ("act" = 1)</summary>
    public bool IsActive { get; set; }

    /// <summary>Id of the user who created the unit ("crt")</summary>
    public long CreatorId { get; set; }

    /// <summary>Id of the account (resource) the unit is billed to ("bact")</summary>
    public long AccountId { get; set; }
}
