using System.Windows;
using LabWorksApp.Views;

namespace LabWorksApp;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void BtnOpenLab1_Click(object sender, RoutedEventArgs e) => OpenLab1();
    private void BtnOpenLab2_Click(object sender, RoutedEventArgs e) => OpenLab2();
    private void BtnOpenLab4_Click(object sender, RoutedEventArgs e) => OpenLab4();
    private void BtnOpenLab5_Click(object sender, RoutedEventArgs e) => OpenLab5();
    private void BtnOpenLab7_Click(object sender, RoutedEventArgs e) => OpenLab7();

    private void BtnOpenSelectedLab_Click(object sender, RoutedEventArgs e)
    {
        int selected = ComboLabSelect.SelectedIndex;
        if (selected == 0)
        {
            OpenLab1();
        }
        else if (selected == 1)
        {
            OpenLab2();
        }
        else if (selected == 3)
        {
            OpenLab4();
        }
        else if (selected == 4)
        {
            OpenLab5();
        }
        else if (selected == 5)
        {
            OpenLab7();
        }
        else
        {
            int labNum = selected + 1;
            MessageBox.Show(
                $"Лабораторная работа №{labNum} находится в разработке.\nВ данный момент доступны Лабораторные работы №1, №2, №4, №5 и №7.",
                $"Лабораторная работа №{labNum}",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void BtnPlaceholder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement el && el.Tag is string tagStr)
        {
            MessageBox.Show(
                $"Лабораторная работа №{tagStr} находится в разработке.\nДоступны Лабораторные работы №1, №2, №4, №5 и №7.",
                $"Лабораторная работа №{tagStr}",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void OpenLab1() => new Lab1Window().Show();
    private void OpenLab2() => new Lab2Window().Show();
    private void OpenLab4() => new Lab4Window().Show();
    private void OpenLab5() => new Lab5Window().Show();
    private void OpenLab7() => new Lab7Window().Show();
}
