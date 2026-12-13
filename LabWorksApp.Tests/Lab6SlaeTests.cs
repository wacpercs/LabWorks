using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using LabWorksApp.Models;
using LabWorksApp.Services;
using LabWorksApp.Services.Mathematics;

namespace LabWorksApp.Tests;

public class Lab6SlaeTests
{
    [Theory]
    [InlineData(SlaeMethodType.Gauss)]
    [InlineData(SlaeMethodType.GaussJordan)]
    [InlineData(SlaeMethodType.Cramer)]
    public async Task AllMethods_Solve3x3System_ForBothEquationForms(SlaeMethodType method)
    {
        var solver = new SlaeSolverService();
        // Exact X = [2, -1, 3]
        // A*X = [4, 3, 3]
        var a = new double[,]
        {
            { 1, 1, 1 },
            { 2, -2, -1 },
            { -1, 1, 2 }
        };

        // Форма A*X + B = 0 => B = [-4, -3, -3]
        var bPlusZero = new double[] { -4, -3, -3 };
        var resZero = await solver.SolveAsync(a, bPlusZero, method, SlaeEquationForm.AXPlusBEqualsZero);
        Assert.True(resZero.IsSuccess);
        Assert.Equal(2.0, resZero.Solution[0], 6);
        Assert.Equal(-1.0, resZero.Solution[1], 6);
        Assert.Equal(3.0, resZero.Solution[2], 6);
        Assert.InRange(resZero.MaxResidual, 0.0, 1e-10);

        // Форма A*X = B => B = [4, 3, 3]
        var bEquals = new double[] { 4, 3, 3 };
        var resEq = await solver.SolveAsync(a, bEquals, method, SlaeEquationForm.AXEqualsB);
        Assert.True(resEq.IsSuccess);
        Assert.Equal(2.0, resEq.Solution[0], 6);
        Assert.Equal(-1.0, resEq.Solution[1], 6);
        Assert.Equal(3.0, resEq.Solution[2], 6);
        Assert.InRange(resEq.MaxResidual, 0.0, 1e-10);
    }

    [Theory]
    [InlineData(SlaeMethodType.Gauss)]
    [InlineData(SlaeMethodType.GaussJordan)]
    [InlineData(SlaeMethodType.Cramer)]
    public void AllMethods_HandleZeroDiagonalViaPivoting(SlaeMethodType method)
    {
        var solver = new SlaeSolverService();
        var a = new double[,]
        {
            { 0, 2, 1, -1 },
            { 3, 0, -1, 2 },
            { 1, 1, 0, 1 },
            { 2, -1, 3, 0 }
        };
        var b = new double[] { -5, -1, -4, -3 };

        var res = solver.Solve(a, b, method, SlaeEquationForm.AXPlusBEqualsZero);

        Assert.True(res.IsSuccess);
        Assert.Equal(4, res.Solution.Length);
        Assert.InRange(res.MaxResidual, 0.0, 1e-9);
    }

    [Theory]
    [InlineData(SlaeMethodType.Gauss)]
    [InlineData(SlaeMethodType.GaussJordan)]
    [InlineData(SlaeMethodType.Cramer)]
    public async Task AllMethods_Solve50x50SystemWithLargeCoefficients_WithoutOverflow(SlaeMethodType method)
    {
        var generator = new MatrixGeneratorService();
        var solver = new SlaeSolverService();

        var (a, b) = generator.Generate(50, -500, 500, integersOnly: true);
        var res = await solver.SolveAsync(a, b, method, SlaeEquationForm.AXPlusBEqualsZero);

        Assert.True(res.IsSuccess);
        Assert.Equal(50, res.Solution.Length);
        Assert.InRange(res.MaxResidual, 0.0, 1e-6);
        Assert.NotEmpty(res.FormattedDeterminant);
    }

    [Fact]
    public void Solver_HandlesTinyScaleAndSingularAndInvalidInputs()
    {
        var solver = new SlaeSolverService();

        // Малый масштаб коэффициентов (~1e-5)
        var tinyA = new double[,] { { 2e-5, 1e-5 }, { 1e-5, 3e-5 } };
        var tinyB = new double[] { -4e-5, -7e-5 }; // x = [1, 2] для AX + B = 0
        var tinyRes = solver.Solve(tinyA, tinyB, SlaeMethodType.Gauss, SlaeEquationForm.AXPlusBEqualsZero);
        Assert.True(tinyRes.IsSuccess);
        Assert.Equal(1.0, tinyRes.Solution[0], 6);
        Assert.Equal(2.0, tinyRes.Solution[1], 6);

        // Вырожденная матрица
        var singA = new double[,] { { 1, 2, 3 }, { 2, 4, 6 }, { 1, 1, 1 } };
        var singB = new double[] { -6, -12, -3 };
        foreach (var method in new[] { SlaeMethodType.Gauss, SlaeMethodType.GaussJordan, SlaeMethodType.Cramer })
        {
            var res = solver.Solve(singA, singB, method);
            Assert.False(res.IsSuccess);
            Assert.Equal(0, res.DeterminantSign);
        }

        // Неверная размерность и NaN
        Assert.Throws<ArgumentException>(() => solver.Solve(new double[1, 1], new double[1], SlaeMethodType.Gauss));
        Assert.Throws<ArgumentException>(() => solver.Solve(new double[51, 51], new double[51], SlaeMethodType.Gauss));
        Assert.Throws<ArgumentException>(() => solver.Solve(new double[2, 3], new double[2], SlaeMethodType.Gauss));
        Assert.Throws<ArgumentException>(() => solver.Solve(new double[,] { { double.NaN, 1 }, { 1, 1 } }, new double[] { 1, 2 }, SlaeMethodType.Gauss));
    }

    [Fact]
    public void MatrixGenerator_RespectsSizeAndBounds_AndProducesInvertibleMatrix()
    {
        var generator = new MatrixGeneratorService();
        foreach (int n in new[] { 2, 5, 25, 50 })
        {
            var (a, b) = generator.Generate(n, -10, 10, integersOnly: true);
            Assert.Equal(n, a.GetLength(0));
            Assert.Equal(n, a.GetLength(1));
            Assert.Equal(n, b.Length);
            Assert.NotEqual(0, SlaeSolverService.ComputeDeterminantLog(a).Sign);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => generator.Generate(1, -5, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => generator.Generate(51, -5, 5));
        Assert.Throws<ArgumentException>(() => generator.Generate(3, 0, 0));
    }

    [Fact]
    public void ExcelImportAndExportOnNewSheet_WorkEndToEnd()
    {
        var importer = new DataImportService();
        var exporter = new SlaeExcelExportService();
        var solver = new SlaeSolverService();

        Assert.Equal("A", SlaeExcelExportService.GetExcelColumnName(0));
        Assert.Equal("Z", SlaeExcelExportService.GetExcelColumnName(25));
        Assert.Equal("AA", SlaeExcelExportService.GetExcelColumnName(26));
        Assert.Equal("AZ", SlaeExcelExportService.GetExcelColumnName(51));

        // Проверка импорта из CSV
        string csv = "x1;x2;B\r\n2,0; 1,0; -5,0\r\n1,0; -1,0; -1,0";
        var (aCsv, bCsv) = importer.ImportSlaeFromDelimitedText(csv);
        Assert.Equal(2, bCsv.Length);
        Assert.Equal(2.0, aCsv[0, 0], 6);
        Assert.Equal(-5.0, bCsv[0], 6);

        var rGauss = solver.Solve(aCsv, bCsv, SlaeMethodType.Gauss, SlaeEquationForm.AXPlusBEqualsZero);
        Assert.True(rGauss.IsSuccess);

        string tempXlsx = Path.Combine(Path.GetTempPath(), $"test_slae_{Guid.NewGuid():N}.xlsx");
        try
        {
            // 1. Создание новой книги Excel и проверка обратного чтения
            exporter.ExportToNewWorkbook(tempXlsx, aCsv, bCsv, SlaeEquationForm.AXPlusBEqualsZero, new[] { rGauss }, "Исходные данные");
            Assert.True(File.Exists(tempXlsx));

            // 2. Добавление второго нового листа в существующий файл Excel
            string addedName = exporter.AppendToNewWorksheet(tempXlsx, aCsv, bCsv, SlaeEquationForm.AXPlusBEqualsZero, new[] { rGauss }, "Новый лист");
            Assert.Equal("Новый лист", addedName);

            using var zip = ZipFile.OpenRead(tempXlsx);
            Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));
            Assert.NotNull(zip.GetEntry("xl/worksheets/sheet2.xml"));

            using var wbStream = zip.GetEntry("xl/workbook.xml")!.Open();
            var wbDoc = XDocument.Load(wbStream);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var sheetNames = wbDoc.Descendants(ns + "sheet").Select(s => s.Attribute("name")?.Value).ToList();
            Assert.Equal(new[] { "Исходные данные", "Новый лист" }, sheetNames);
        }
        finally
        {
            if (File.Exists(tempXlsx)) File.Delete(tempXlsx);
        }
    }
}
