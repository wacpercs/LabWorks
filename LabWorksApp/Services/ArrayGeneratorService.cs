namespace LabWorksApp.Services;

public class ArrayGeneratorService
{
    public const int MaxArraySize = 500_000;
    public const int MaxVisualizationElements = 50;

    public int[] Generate(int minVal, int maxVal, int count)
    {
        if (count < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Количество элементов должно быть не менее 1.");
        }

        if (count > MaxArraySize)
        {
            throw new ArgumentOutOfRangeException(nameof(count), $"Количество элементов не должно превышать {MaxArraySize:N0} во избежание переполнения памяти.");
        }

        if (minVal > maxVal)
        {
            (minVal, maxVal) = (maxVal, minVal);
        }

        var result = new int[count];
        for (int i = 0; i < count; i++)
        {
            result[i] = Random.Shared.Next(minVal, maxVal + 1);
        }

        return result;
    }
}
