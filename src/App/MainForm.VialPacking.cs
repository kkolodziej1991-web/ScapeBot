using System;
using System.Windows.Forms;
namespace LuaActions {
    public sealed partial class MainForm {
        void OpenBackpackSorter() {
            if(worker!=null&&worker.IsAlive){Log("Stop the current bot session before opening the backpack sorter.");return;}
            if(tradeMacros!=null&&tradeMacros.Active)tradeMacros.StopHelper();
            var game=games.SelectedItem as GameChoice;
            if(game==null){Log("Select the intended game character first.");return;}
            using(var form=new BackpackRebuildForm(game,Log))form.ShowDialog(this);
        }
        void OpenVialPacking() {
            if(worker!=null&&worker.IsAlive){Log("Stop the current bot session before opening vial packing.");return;}
            if(tradeMacros!=null&&tradeMacros.Active)tradeMacros.StopHelper();
            var game=games.SelectedItem as GameChoice;
            if(game==null){Log("Select the intended game character first.");return;}
            using(var form=new VialPackingForm(game,Log,persistSettings?root:null))form.ShowDialog(this);
        }
    }
}
