#if TEST
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using static Util;

sealed partial class Tray {
    // Render the real WPF templates offscreen with synthetic data only.
    public static void RenderMenus(){
        Directory.CreateDirectory("bin");
        foreach(bool dark in new[]{true,false})using(var ui=new Tray(true,dark)){
            var licenses=ui.CreateLicenseWindow();
            var notices=((TextBox)licenses.Content).Text;
            Need(notices.Contains("LicenseRef-MITNC-1.0")&&notices.Contains("Antoine Aubry"),"license notices");
            licenses.Close();
            ui.now=new Snapshot{Online=true,CanStart=true,CanTest=true,Group="AI",Leaf="Example",Names=new[]{"Example"}};
            ui.Paint();
            Need(ui.L("State").Text=="已关闭"&&ui.L("TestTime").Text=="","idle panel");
            ui.now.Healthy=ui.now.Active=dark;
            ui.result=new Quality{Delay="88",Jitter="4.0",Ratio="10/10",TlsOk=true,Time="17:23"};
            ui.Paint();
            Need(ui.L("State").Text==(dark?"已开启":"已关闭")&&ui.L("TestTime").Text=="17:23","status and test time");
            var panel=(FrameworkElement)ui.win.Content;
            var size=new Size(ui.win.Width,ui.win.Height);
            panel.Measure(size);panel.Arrange(new Rect(size));panel.UpdateLayout();
            var main=new DrawingVisual();
            using(var dc=main.RenderOpen())
                dc.DrawRectangle(new VisualBrush(panel){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(size)},null,new Rect(size));
            Save(main,size,dark?"bin/dark-main.png":"bin/light-main.png");
            foreach(bool tray in new[]{false,true}){
                ui.PrepareMenu(tray);
                var m=ui.menu;
                ui.Item("Login").IsChecked=dark;
                m.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                m.Arrange(new Rect(m.DesiredSize));m.UpdateLayout();
                panel.UpdateLayout();
                Need(m.ActualWidth>=224 && m.ActualHeight>(tray?270:130),"menu size "+m.RenderSize);
                Need(m.Items.OfType<MenuItem>().Count(x=>x.Visibility==Visibility.Visible)==(tray?8:3),"menu items");
                var icon=ui.Item("Login");
                Need((string)icon.Header=="开机自启"&&Math.Abs(icon.ActualHeight-34)<1&&icon.ActualWidth>190,"login row size");
                var picture=new DrawingVisual();
                using(var dc=picture.RenderOpen()){
                    dc.DrawRectangle(new SolidColorBrush(dark?Color.FromRgb(17,17,17):Color.FromRgb(245,245,245)),null,new Rect(size));
                    var at=new Point(0,0);
                    if(!tray){
                        dc.DrawRectangle(new VisualBrush(panel){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(size)},null,new Rect(size));
                        var more=ui.Bn("More");
                        at=more.TranslatePoint(m.CustomPopupPlacementCallback(m.RenderSize,more.RenderSize,new Point())[0].Point,panel)+new Vector(8,8);
                    }else at=new Point((size.Width-m.ActualWidth)/2,(size.Height-m.ActualHeight)/2);
                    dc.PushTransform(new TranslateTransform(at.X,at.Y));
                    dc.DrawRectangle(new VisualBrush(m){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(m.RenderSize)},null,new Rect(m.RenderSize));
                    dc.Pop();
                }
                string name="bin/"+(dark?"dark":"light")+(tray?"-tray":"-panel")+".png";
                Save(picture,size,name);
                Console.WriteLine(name+" "+m.RenderSize);
            }
        }
    }
    static void Save(Visual picture,Size size,string name){
        var bmp=new RenderTargetBitmap((int)size.Width*2,(int)size.Height*2,192,192,PixelFormats.Pbgra32);
        bmp.Render(picture);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var file=File.Create(name))enc.Save(file);
    }
}
#endif
