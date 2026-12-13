using System.Windows;
using LabWorksApp.Services;

namespace LabWorksApp.Views;

public enum GoogleImportMode
{
    IntegerArray,
    PointPairs,
    SlaeMatrix
}

public partial class GoogleSheetsImportDialog : Window
{
    private readonly DataImportService _importService = new();
    private readonly GoogleImportMode _mode;

    public int[]? ResultNumbers { get; private set; }
    public List<(double X, double Y)>? ResultPoints { get; private set; }
    public (double[,] A, double[] B)? ResultSlae { get; private set; }

    public GoogleSheetsImportDialog() : this(GoogleImportMode.IntegerArray)
    {
    }

    public GoogleSheetsImportDialog(bool pointsMode)
        : this(pointsMode ? GoogleImportMode.PointPairs : GoogleImportMode.IntegerArray)
    {
    }

    public GoogleSheetsImportDialog(GoogleImportMode mode)
    {
        InitializeComponent();
        _mode = mode;

        if (_mode == GoogleImportMode.PointPairs)
        {
            TxtDialogHeader.Text = "Загрузка координат (X, Y) из Google Таблицы";
            TxtDialogHint.Text = "Ожидаются два столбца в каждой строке: первый столбец — X, второй — Y (вещественные числа).";
            TxtDialogHint.Visibility = Visibility.Visible;
        }
        else if (_mode == GoogleImportMode.SlaeMatrix)
        {
            TxtDialogHeader.Text = "Загрузка матрицы СЛАУ [A | B] из Google Таблицы";
            TxtDialogHint.Text = "Ожидается N строк (2..50), в каждой строке N коэффициентов матрицы A и последний столбец B (всего N+1 чисел).";
            TxtDialogHint.Visibility = Visibility.Visible;
        }
    }

    private async void BtnDownloadUrl_Click(object sender, RoutedEventArgs e)
    {
        TxtError.Visibility = Visibility.Collapsed;
        string url = TxtSheetUrl.Text.Trim();

        if (string.IsNullOrWhiteSpace(url) || url.Contains("..."))
        {
            ShowError("Пожалуйста, введите корректный URL Google Таблицы.");
            return;
        }

        try
        {
            IsEnabled = false;
            Cursor = System.Windows.Input.Cursors.Wait;

            switch (_mode)
            {
                case GoogleImportMode.PointPairs:
                {
                    var points = await _importService.ImportPointsFromGoogleSheetsAsync(url);
                    if (points.Count == 0)
                    {
                        ShowError("Не удалось обнаружить пары координат (X, Y) в таблице.");
                        return;
                    }
                    ResultPoints = points;
                    break;
                }
                case GoogleImportMode.SlaeMatrix:
                {
                    ResultSlae = await _importService.ImportSlaeFromGoogleSheetsAsync(url);
                    break;
                }
                default:
                {
                    var numbers = await _importService.ImportFromGoogleSheetsAsync(url);
                    if (numbers.Length == 0)
                    {
                        ShowError("Не удалось обнаружить числа в таблице.");
                        return;
                    }
                    ResultNumbers = numbers;
                    break;
                }
            }

            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            IsEnabled = true;
            Cursor = System.Windows.Input.Cursors.Arrow;
        }
    }

    private void BtnApplyDirectText_Click(object sender, RoutedEventArgs e)
    {
        TxtError.Visibility = Visibility.Collapsed;
        string text = TxtDirectData.Text.Trim();

        if (string.IsNullOrWhiteSpace(text))
        {
            ShowError("Вставьте числовые данные или разделительный текст из таблицы.");
            return;
        }

        try
        {
            switch (_mode)
            {
                case GoogleImportMode.PointPairs:
                {
                    var points = _importService.ImportPointsFromDelimitedText(text);
                    if (points.Count == 0)
                    {
                        ShowError("В тексте не найдено пар координат (X, Y). Укажите два числа в строке (например: 1.5; 3.2).");
                        return;
                    }
                    ResultPoints = points;
                    break;
                }
                case GoogleImportMode.SlaeMatrix:
                {
                    ResultSlae = _importService.ImportSlaeFromDelimitedText(text);
                    break;
                }
                default:
                {
                    var numbers = _importService.ImportFromDelimitedText(text);
                    if (numbers.Length == 0)
                    {
                        ShowError("В тексте не найдено корректных целых чисел.");
                        return;
                    }
                    ResultNumbers = numbers;
                    break;
                }
            }

            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            ShowError($"Ошибка обработки текста: {ex.Message}");
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void ShowError(string msg)
    {
        TxtError.Text = msg;
        TxtError.Visibility = Visibility.Visible;
    }
}
