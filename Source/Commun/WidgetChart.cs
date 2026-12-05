using System;
using System.Windows.Forms;

internal sealed class WidgetChart
{
    private readonly string settingsKey;
    public bool Visible { get; private set; }

    public WidgetChart(string settingsKey)
    {
        this.settingsKey=settingsKey;
        Visible=WidgetAppearance.Read(settingsKey,"ChartVisible",1)!=0;
    }

    public static string DurationLabel(int seconds)
    {
        return seconds<60?seconds+" s":seconds/60+" min";
    }

    public void AddMenu(ToolStripItemCollection items,Action refresh)
    {
        var item=new ToolStripMenuItem("Afficher le graphique") {Checked=Visible};
        item.Click+=delegate
        {
            Visible=!Visible;
            item.Checked=Visible;
            WidgetAppearance.Write(settingsKey,"ChartVisible",Visible?1:0);
            refresh();
        };
        items.Add(item);
    }
}
