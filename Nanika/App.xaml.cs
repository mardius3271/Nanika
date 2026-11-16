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
                MessageBox.Show("프로그램 시작에 필요한 데이터를 불러오지 못했어요.\n" + "아래 오류의 파일 경로와 내용을 확인해 주세요.\n\n" + ex.Message, "서포터 시작 오류", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(-1);
            }
        }
    }
}
