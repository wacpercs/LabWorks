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
    private void BtnOpenLab3_Click(object sender, RoutedEventArgs e) => OpenLab3();
    private void BtnOpenLab4_Click(object sender, RoutedEventArgs e) => OpenLab4();
    private void BtnOpenLab5_Click(object sender, RoutedEventArgs e) => OpenLab5();
    private void BtnOpenLab6_Click(object sender, RoutedEventArgs e) => OpenLab6();
    private void BtnOpenLab7_Click(object sender, RoutedEventArgs e) => OpenLab7();
    private void BtnOpenLab8_Click(object sender, RoutedEventArgs e) => OpenLab8();

    private void BtnOpenSelectedLab_Click(object sender, RoutedEventArgs e)
    {
        switch (ComboLabSelect.SelectedIndex)
        {
            case 0:
                OpenLab1();
                break;
            case 1:
                OpenLab2();
                break;
            case 2:
                OpenLab3();
                break;
            case 3:
                OpenLab4();
                break;
            case 4:
                OpenLab5();
                break;
            case 5:
                OpenLab6();
                break;
            case 6:
                OpenLab7();
                break;
            case 7:
                OpenLab8();
                break;
            default:
                MessageBox.Show("Выберите лабораторную работу из списка.", "Выбор работы", MessageBoxButton.OK, MessageBoxImage.Information);
                break;
        }
    }

    private void OpenLab1() => new Lab1Window().Show();
    private void OpenLab2() => new Lab2Window().Show();
    private void OpenLab3() => new Lab3Window().Show();
    private void OpenLab4() => new Lab4Window().Show();
    private void OpenLab5() => new Lab5Window().Show();
    private void OpenLab6() => new Lab6Window().Show();
    private void OpenLab7() => new Lab7Window().Show();
    private void OpenLab8() => new Lab8Window().Show();
}
