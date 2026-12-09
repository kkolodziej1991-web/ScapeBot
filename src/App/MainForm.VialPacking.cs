using System;
using System.Windows.Forms;
namespace LuaActions {
    public sealed partial class MainForm {
        void OpenVialPacking() {
            if(worker!=null&&worker.IsAlive){Log("Stop the current bot session before opening vial packing.");return;}
            var game=games.SelectedItem as GameChoice;
            if(game==null){Log("Select the intended game character first.");return;}
            using(var form=new VialPackingForm(game,Log,persistSettings?root:null))form.ShowDialog(this);
        }
    }
}
