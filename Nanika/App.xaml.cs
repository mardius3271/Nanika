using System.Configuration;
using System.Data;
using System.Windows;
using Nanika.Services;

namespace Nanika
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            try
            {
                DialogueCatalog.Initialize();
                MainWindow = new MainWindow();
                MainWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show("대사 파일 또는 프로그램을 불러오지 못했어요.\n" + "Data/dialogue.json의 쉼표, 따옴표, 변수 자리를 확인해 주세요.\n\n" + ex.Message, "서포터 시작 오류", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(-1);
            }
        }
    }
}