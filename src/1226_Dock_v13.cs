using System;
namespace Immersion {
    internal partial class Tools {
        internal BarMode DockMode {get;private set;}
        internal void SetDockMode(BarMode mode){
            DockMode=mode;
            if(Dock!=null)Dock.SetBarMode(mode);
        }
        public void ToggleDock(){
            if(Dock!=null){Dock.Close();return;}
            OpenBar(false);
        }
        internal void OpenBar(bool test){
            var w=new DockWindow(notify,test,data,changed);
            w.SetBarMode(DockMode);
            Dock=w;
            w.Closed+=delegate{Dock=null;changed();};
            w.Show();
            changed();
        }
    }
}
