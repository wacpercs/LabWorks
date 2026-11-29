namespace LabWorksApp.Models;

public class IntegrationStep
{
    public int StepNumber { get; set; }
    public int PartitionCount { get; set; }
    public double StepSizeH { get; set; }
    public double IntegralValue { get; set; }
    public double? DeltaFromPrevious { get; set; }
    public double? RungeErrorEstimate { get; set; }
    public bool IsOptimal { get; set; }

    public string FormattedN => PartitionCount.ToString("N0");
    public string FormattedH => StepSizeH.ToString("F6");
    public string FormattedValue => IntegralValue.ToString("F6");
    public string FormattedDelta => DeltaFromPrevious.HasValue ? DeltaFromPrevious.Value.ToString("E4") : "—";
    public string FormattedRungeError => RungeErrorEstimate.HasValue ? RungeErrorEstimate.Value.ToString("E4") : "—";
    public string StatusText => IsOptimal ? "Оптимальное ✓" : "Неоптимальное";
    public string PickerLabel => $"Шаг {StepNumber}: n = {PartitionCount:N0} ({(IsOptimal ? "опт." : "неопт.")})";
}
