using System.Globalization;

namespace LabWorksApp.Services.Mathematics;

public record GeneratedIntegralData(
    string Formula,
    double A,
    double B,
    double Epsilon,
    string Description)
{
    public string FormattedA => A.ToString("G4", CultureInfo.InvariantCulture);
    public string FormattedB => B.ToString("G4", CultureInfo.InvariantCulture);
    public string FormattedEpsilon => Epsilon.ToString("G4", CultureInfo.InvariantCulture);
}

/// <summary>
/// Генератор корректных произвольных входных данных (формула, интервал, точность) для ЛР №5.
/// Гарантирует отсутствие деления на ноль и область определения функции на всем отрезке [a; b].
/// </summary>
public class IntegralDataGeneratorService
{
    private static readonly double[] Epsilons = [0.01, 0.005, 0.001, 0.0005, 0.0001];

    public GeneratedIntegralData GenerateRandom()
    {
        var rng = Random.Shared;
        double eps = Epsilons[rng.Next(Epsilons.Length)];
        int family = rng.Next(4);

        return family switch
        {
            0 => GeneratePolynomial(rng, eps),
            1 => GenerateTrigonometric(rng, eps),
            2 => GenerateExponential(rng, eps),
            _ => GenerateRationalOrRadical(rng, eps)
        };
    }

    private static GeneratedIntegralData GeneratePolynomial(Random rng, double eps)
    {
        int c3 = rng.Next(-2, 3);
        int c2 = rng.Next(-3, 5);
        int c1 = rng.Next(-4, 5);
        int c0 = rng.Next(1, 7);

        if (c3 == 0 && c2 == 0)
            c2 = 2;

        var parts = new List<string>();
        if (c3 != 0) parts.Add(c3 == 1 ? "x^3" : c3 == -1 ? "-x^3" : $"{c3}*x^3");
        if (c2 != 0) parts.Add(FormatSignedTerm(c2, "x^2", parts.Count == 0));
        if (c1 != 0) parts.Add(FormatSignedTerm(c1, "x", parts.Count == 0));
        if (c0 != 0) parts.Add(FormatSignedConstant(c0, parts.Count == 0));

        string formula = string.Join(" ", parts);
        double a = rng.Next(-3, 2);
        double b = a + rng.Next(2, 6);

        return new GeneratedIntegralData(formula, a, b, eps, "Случайный полином");
    }

    private static GeneratedIntegralData GenerateTrigonometric(Random rng, double eps)
    {
        int amp = rng.Next(1, 5);
        int freq = rng.Next(1, 4);
        int shift = rng.Next(1, 4);
        bool useSin = rng.Next(2) == 0;
        string trig = useSin ? "sin" : "cos";

        string freqPart = freq == 1 ? "x" : $"{freq}*x";
        string ampPart = amp == 1 ? "" : $"{amp}*";
        string formula = $"{ampPart}{trig}({freqPart}) + {shift}";

        double a = Math.Round(rng.Next(-2, 2) * 0.5, 1);
        double b = Math.Round(a + 1.5 + rng.Next(1, 5) * 0.5, 1);

        return new GeneratedIntegralData(formula, a, b, eps, "Случайная тригонометрическая функция");
    }

    private static GeneratedIntegralData GenerateExponential(Random rng, double eps)
    {
        int amp = rng.Next(1, 5);
        double rate = rng.Next(1, 4) * 0.5;
        int offset = rng.Next(0, 4);

        string rateStr = rate.ToString("G4", CultureInfo.InvariantCulture);
        string formula = offset > 0
            ? $"{amp}*exp(-{rateStr}*x) + {offset}"
            : $"{amp}*exp(-{rateStr}*x)";

        double a = rng.Next(0, 2);
        double b = a + rng.Next(2, 5);

        return new GeneratedIntegralData(formula, a, b, eps, "Случайная экспоненциальная функция");
    }

    private static GeneratedIntegralData GenerateRationalOrRadical(Random rng, double eps)
    {
        if (rng.Next(2) == 0)
        {
            int num = rng.Next(2, 8);
            int den = rng.Next(1, 5);
            string formula = $"{num} / (x^2 + {den})";
            double a = rng.Next(-3, 1);
            double b = a + rng.Next(2, 6);
            return new GeneratedIntegralData(formula, a, b, eps, "Рациональная гладкая функция");
        }
        else
        {
            int shift = rng.Next(2, 6);
            int coeff = rng.Next(1, 4);
            string formula = coeff == 1 ? $"sqrt(x + {shift})" : $"{coeff}*sqrt(x + {shift})";
            double a = -shift + 1;
            double b = a + rng.Next(2, 6);
            return new GeneratedIntegralData(formula, a, b, eps, "Иррациональная функция (ОДЗ гарантирована)");
        }
    }

    private static string FormatSignedTerm(int coeff, string varPart, bool isFirst)
    {
        if (isFirst)
            return coeff == 1 ? varPart : coeff == -1 ? $"-{varPart}" : $"{coeff}*{varPart}";

        string sign = coeff >= 0 ? "+" : "-";
        int abs = Math.Abs(coeff);
        return abs == 1 ? $"{sign} {varPart}" : $"{sign} {abs}*{varPart}";
    }

    private static string FormatSignedConstant(int val, bool isFirst)
    {
        if (isFirst)
            return val.ToString(CultureInfo.InvariantCulture);
        return val >= 0 ? $"+ {val}" : $"- {Math.Abs(val)}";
    }
}
