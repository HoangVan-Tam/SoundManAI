using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Threading;
using System.Net;
using System.Net.NetworkInformation;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    readonly TextBlock scores=Text(""),taste=Text("");
    readonly CheckBox learnMix=new(){Content="Học khi giữ bản phối"};
    readonly Button useStyle=Button("Dùng thể loại đã học");
    string PreferencePath=>MixPreferences.FileName(folder,Demo,Band,Venue);
    readonly Button share=Button("Mở phiên HTTPS");
    readonly ComboBox access=Box(["Chỉ xem","Monitor riêng","Mixer mô phỏng"],0,175);
    readonly ComboBox busAccess=Box(Enumerable.Range(1,6).Select(i=>$"Bus {i}").ToArray(),0,105);
    readonly ComboBox network=new(){Width=170};
    readonly TextBox invitation=new(){IsReadOnly=true,IsVisible=false,TextWrapping=Avalonia.Media.TextWrapping.Wrap};
    RemoteConsole? remote;
    readonly DispatcherTimer expiry=new(){Interval=TimeSpan.FromMinutes(30)};

    void SessionTools()
    {
        scores.TextWrapping=taste.TextWrapping=Avalonia.Media.TextWrapping.Wrap;
        ToolTip.SetTip(scores,"Điểm kỹ thuật trừ tối đa 40 điểm cho đỉnh vượt −12 dBFS, 35 cho chênh mức và 25 cho lệch phổ. Độ tin cậy dựa trên số ô phổ và tỷ lệ kênh đủ dữ liệu.");
        Children.Add(scores);
        var reload=Button("Xem sở thích");
        reload.Click+=(_,_)=>ReadTaste(false);
        useStyle.Click+=(_,_)=>ReadTaste(true);
        Children.Add(Row(learnMix,reload,useStyle));
        Children.Add(taste);
        foreach(var field in new[]{bandName,venue})field.TextChanged+=(_,_)=>{taste.Text="";learnMix.IsChecked=false;};
        mode.SelectionChanged+=(_,_)=>{taste.Text="";learnMix.IsChecked=false;EndRemote();};
        direction.SelectionChanged+=(_,_)=>EndRemote();
        var panel=new StackPanel{Spacing=6};
        panel.Children.Add(Text("127.0.0.1 chỉ dùng trên máy này. Chọn IP LAN cho điện thoại • 30 phút • Xác minh vân tay chứng chỉ trên thiết bị trước khi nhập mã."));
        try
        {
            network.ItemsSource=new[]{IPAddress.Loopback}.Concat(NetworkInterface.GetAllNetworkInterfaces()
                .Where(n=>n.OperationalStatus==OperationalStatus.Up).SelectMany(n=>n.GetIPProperties().UnicastAddresses)
                .Select(a=>a.Address).Where(RemoteConsole.Local)).Distinct().ToArray();
        }
        catch(NetworkInformationException){network.ItemsSource=new[]{IPAddress.Loopback};}
        network.SelectedIndex=0;
        busAccess.IsVisible=false;
        access.SelectionChanged+=(_,_)=>busAccess.IsVisible=access.SelectedIndex==1;
        panel.Children.Add(Row(network,access,busAccess,share));
        panel.Children.Add(invitation);
        monitorView.Children.Add(new Expander{Header="Điều khiển từ xa • iPad / điện thoại / trình duyệt",Content=panel});
        expiry.Tick+=(_,_)=>EndRemote();
        share.Click+=async (_,_)=>{
            if(remote!=null){EndRemote();return;}
            if(network.SelectedItem is not IPAddress ip)return;
            var role=(RemoteRole)access.SelectedIndex;
            if(!Demo && role!=RemoteRole.Viewer)
            {status.Text="XR18 thật chỉ hỗ trợ xem từ xa. Hãy chọn Chỉ xem.";return;}
            int bus=busAccess.SelectedIndex;
            share.IsEnabled=false;
            try
            {
                RemoteConsole? session=null;
                session=new(ip,role,async move=>await Dispatcher.UIThread.InvokeAsync(()=>
                    remote==session && showing?RemoteAction(role,bus,move):null));
                remote=session;
                network.IsEnabled=access.IsEnabled=busAccess.IsEnabled=false;
                await session.Start();
                if(remote!=session)return;
                invitation.Text=$"{session.Address}   •   Mã {session.Code}\nSHA-256 {session.Fingerprint}";
                invitation.IsVisible=true;
                share.Content="Đóng phiên";
                expiry.Start();
            }
            catch(Exception ex){EndRemote();status.Text="Không mở được phiên • "+ex.Message;}
            finally{share.IsEnabled=true;}
        };
    }

    async void EndRemote()
    {
        expiry.Stop();
        var old=remote;remote=null;
        network.IsEnabled=access.IsEnabled=busAccess.IsEnabled=true;
        invitation.IsVisible=false;invitation.Text="";
        share.Content="Mở phiên HTTPS";
        if(old!=null)try{await old.DisposeAsync();}catch(Exception ex){status.Text=ex.Message;}
    }

    RemoteView? RemoteAction(RemoteRole role,int bus,RemoteMove? move)
    {
        bool monitor=role==RemoteRole.Monitor;
        bool write=Demo && Manual && role!=RemoteRole.Viewer;
        if(move!=null)
        {
            if(!write)return null;
            int n=move.Channel;
            float raw=move.Value/1000f;
            if(monitor)console.SetSend(n-1,bus,raw);
            else
            {
                if(!desk!.TakeFader(n,Math.Max(BandLevels.Raw(-45),raw)))return null;
                chosenLocks.Add((n,LiveControl.Fader));
            }
            RefreshBoard();
        }
        var channels=Enumerable.Range(1,16).Select(n=>{
            float? raw=monitor?console.Send(n-1,bus):Demo?desk?.ConsoleFader(n):receivedFaders[n-1];
            return new RemoteChannel($"CH {n:00} • {Identity(n-1).Name}",(int)Math.Round((raw??0)*1000));
        }).ToArray();
        return new((Demo?"Mô phỏng":"XR18")+(monitor?$" • Bus {bus+1}":" • Main LR"),write,channels);
    }

    void ReadTaste(bool apply)
    {
        try
        {
            var p=MixPreferences.Load(PreferencePath);
            if(p.Preferred is not {} style){taste.Text="Chưa có phiên đã duyệt cho ban nhạc và địa điểm này.";return;}
            taste.Text=$"{Band} • {Venue} • {p.Sessions} phiên • {style} • Fader trung bình (dB) • "+
                string.Join(" / ",p.Levels.Select(x=>$"{x.Key.Name()} {x.Value:F1}"));
            if(apply && active==null && desk?.Pending!=true)genre.SelectedIndex=(int)style;
        }
        catch(Exception ex){taste.Text="Không đọc được sở thích • "+ex.Message;}
    }

    void RememberMix((Instrument Role,double Db)[] sample)
    {
        try
        {
            if(sample.Length==0){taste.Text="Không có fader hợp lệ để học.";return;}
            var path=PreferencePath;
            MixPreferences.Load(path).Learn(true,Style,sample).Save(path);
            ReadTaste(false);
        }
        catch(Exception ex){taste.Text="Đã giữ bản phối nhưng không lưu được sở thích • "+ex.Message;}
    }
}
