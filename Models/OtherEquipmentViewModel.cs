namespace appdevPUPSCOUT.Models;

public class OtherEquipmentGroup
{
    public int RoomId { get; set; }
    public string RoomName { get; set; } = string.Empty;
    public string OtherName { get; set; } = string.Empty;
    public string NormalizedOtherName { get; set; } = string.Empty;
    public int OpenCount { get; set; }
    public int TotalCount { get; set; }
    public List<Equipment> EquipmentOptions { get; set; } = new();
}

public class OtherEquipmentViewModel
{
    public List<OtherEquipmentGroup> Groups { get; set; } = new();
}
