using System.IO;
using System.IO.Compression;
using LabWorksApp.Services;
using LabWorksApp.Services.Mathematics;

namespace LabWorksApp.Tests;

public class Lab3LeastSquaresTests
{
    [Fact]
    public void FitLinear_ExactCollinearPoints_FindsExactCoefficients()
    {
        var solver = new LeastSquaresService();
        // y = 2*x + 3
        var pts = new (double X, double Y)[]
        {
            (-2, -1), (0, 3), (1, 5), (3, 9), (5, 13)
        };

        var res = solver.Fit(pts, degree: 1);

        Assert.Equal(1, res.Degree);
        Assert.Equal(3.0, res.A0, 6);
        Assert.Equal(2.0, res.A1, 6);
        Assert.InRange(res.SumSquaredErrors, 0.0, 1e-10);
        Assert.InRange(res.RSquared, 0.999999, 1.000001);
        Assert.Equal(23.0, res.Evaluate(10.0), 6);
        Assert.Equal("y = 2*x + 3", res.FormulaText);
    }

    [Fact]
    public void FitQuadratic_ExactParabolaPoints_FindsExactCoefficients()
    {
        var solver = new LeastSquaresService();
        // y = x^2 - 4*x + 5
        var pts = new (double X, double Y)[]
        {
            (-1, 10), (0, 5), (1, 2), (2, 1), (4, 5), (5, 10)
        };

        var res = solver.Fit(pts, degree: 2);

        Assert.Equal(2, res.Degree);
        Assert.Equal(5.0, res.A0, 6);
        Assert.Equal(-4.0, res.A1, 6);
        Assert.Equal(1.0, res.A2, 6);
        Assert.InRange(res.SumSquaredErrors, 0.0, 1e-10);
        Assert.InRange(res.RSquared, 0.999999, 1.000001);
        Assert.Equal(10.0, res.Evaluate(5.0), 6);
        Assert.Equal("y = x^2 - 4*x + 5", res.FormulaText);
    }

    [Fact]
    public void FitQuadratic_OutperformsLinearOnNoisyCurvedData_AndSatisfiesOrthogonality()
    {
        var solver = new LeastSquaresService();
        var pts = new (double X, double Y)[]
        {
            (-2, 9.3), (-1, 5.4), (0, 3.1), (1, 1.4), (2, 1.1),
            (3, 1.6), (4, 2.8), (5, 5.7), (6, 9.1)
        };

        var linear = solver.Fit(pts, 1);
        var quad = solver.Fit(pts, 2);

        Assert.True(quad.SumSquaredErrors < linear.SumSquaredErrors);
        Assert.True(quad.RSquared > linear.RSquared);

        // Нормальные уравнения: сумма остатков и сумма x_i * остаток равны 0
        double sumErr = pts.Sum(p => p.Y - quad.Evaluate(p.X));
        double sumXErr = pts.Sum(p => p.X * (p.Y - quad.Evaluate(p.X)));
        Assert.InRange(sumErr, -1e-9, 1e-9);
        Assert.InRange(sumXErr, -1e-8, 1e-8);
    }

    [Fact]
    public void FitQuadratic_HandlesLargeShiftedAndTinyXCoordinatesWithoutIllConditioning()
    {
        var solver = new LeastSquaresService();

        // Большие сдвинутые значения (например, годы 2020..2025)
        var largePts = new (double X, double Y)[]
        {
            (2020, 10), (2021, 15), (2022, 24), (2023, 37), (2024, 54)
        };
        // y = 2*(x - 2020)^2 + 3*(x - 2020) + 10
        var largeRes = solver.Fit(largePts, 2);
        Assert.Equal(2.0, largeRes.A2, 4);
        Assert.InRange(largeRes.Evaluate(2025), 74.99, 75.01); // 2*25 + 3*5 + 10 = 75

        // Малые значения порядка 1e-4
        var tinyPts = new (double X, double Y)[]
        {
            (1e-4, 2), (2e-4, 4), (3e-4, 8), (4e-4, 14)
        };
        var tinyRes = solver.Fit(tinyPts, 2);
        Assert.InRange(tinyRes.SumSquaredErrors, 0.0, 1e-8);
    }

    [Fact]
    public void Fit_ThrowsOnDegenerateOrInvalidData()
    {
        var solver = new LeastSquaresService();

        Assert.Throws<InvalidOperationException>(() => solver.Fit(new[] { (1.0, 2.0) }, 1));
        Assert.Throws<InvalidOperationException>(() => solver.Fit(new[] { (5.0, 1.0), (5.0, 3.0), (5.0, 7.0) }, 1));
        Assert.Throws<InvalidOperationException>(() => solver.Fit(new[] { (1.0, 2.0), (2.0, 4.0) }, 2));
        Assert.Throws<InvalidOperationException>(() => solver.Fit(new[] { (1.0, 2.0), (2.0, 4.0), (2.0, 5.0) }, 2));
        Assert.Throws<ArgumentException>(() => solver.Fit(new[] { (1.0, double.NaN), (2.0, 4.0) }, 1));
    }

    [Fact]
    public void PointGenerator_GeneratesIndependentPointsInsideRequestedBounds()
    {
        var generator = new PointGeneratorService();
        var pts = generator.GenerateRandomPoints(-5.0, 12.0, -10.0, 30.0, 25);

        Assert.Equal(25, pts.Count);
        Assert.All(pts, p =>
        {
            Assert.InRange(p.X, -5.0, 12.0);
            Assert.InRange(p.Y, -10.0, 30.0);
        });

        // Перевёрнутые границы корректно меняются местами
        var swapped = generator.GenerateRandomPoints(10.0, -2.0, 5.0, 0.0, 10);
        Assert.Equal(10, swapped.Count);
        Assert.All(swapped, p =>
        {
            Assert.InRange(p.X, -2.0, 10.0);
            Assert.InRange(p.Y, 0.0, 5.0);
        });

        Assert.Throws<ArgumentException>(() => generator.GenerateRandomPoints(3.0, 3.0, 0.0, 10.0, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => generator.GenerateRandomPoints(0.0, 5.0, 0.0, 5.0, 1));
    }

    [Fact]
    public void DataImport_ImportsPointPairsFromCsvTsvAndExcel()
    {
        var importer = new DataImportService();

        // CSV с русскими запятыми и заголовком
        string csv = "X;Y\r\n-1,5; 2,25\r\n0,5; 4,75\r\n\"3,5\",\"8,5\"";
        var csvPts = importer.ImportPointsFromDelimitedText(csv);
        Assert.Equal(3, csvPts.Count);
        Assert.Equal((-1.5, 2.25), csvPts[0]);
        Assert.Equal((0.5, 4.75), csvPts[1]);
        Assert.Equal((3.5, 8.5), csvPts[2]);

        // Пробельный разделитель с русскими десятичными запятыми
        string spaceRu = "1,5 2,5\n3,5 6,5";
        var spacePts = importer.ImportPointsFromDelimitedText(spaceRu);
        Assert.Equal(new[] { (1.5, 2.5), (3.5, 6.5) }, spacePts);

        // Excel .xlsx
        string tempXlsx = Path.Combine(Path.GetTempPath(), $"test_pts_{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var zip = ZipFile.Open(tempXlsx, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("xl/worksheets/sheet1.xml");
                using var writer = new StreamWriter(entry.Open());
                writer.Write(@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<worksheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
  <sheetData>
    <row r=""1"">
      <c r=""A1"" t=""inlineStr""><is><t>X</t></is></c>
      <c r=""B1"" t=""inlineStr""><is><t>Y</t></is></c>
    </row>
    <row r=""2"">
      <c r=""A2""><v>1.5</v></c>
      <c r=""B2""><v>4.2</v></c>
    </row>
    <row r=""3"">
      <c r=""A3""><v>-2.0</v></c>
      <c r=""B3""><v>7.8</v></c>
    </row>
  </sheetData>
</worksheet>");
            }

            var xlsxPts = importer.ImportPointsFromExcel(tempXlsx);
            Assert.Equal(new[] { (1.5, 4.2), (-2.0, 7.8) }, xlsxPts);
        }
        finally
        {
            if (File.Exists(tempXlsx)) File.Delete(tempXlsx);
        }
    }
}
