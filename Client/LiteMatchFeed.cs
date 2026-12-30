using System;
using System.Drawing;
using Graphics = DeadSignalNative.ShooterCanvas;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private struct MatchNotice
        {
            public string Line, Victim;
            public double Time;
            public int Seat;
        }
        private readonly MatchNotice[] recentEliminations=new MatchNotice[6];
        private readonly MatchNotice[] killConfirmations=new MatchNotice[2];
        private void ReportElimination(int seat,string attacker,string victim,bool victimBot)
        {
            if (!deathmatchActive || !LiteOffline.Enabled) return;
            string who=(seat<0?"[BOT] ":"")+attacker;
            string whom=(victimBot?"[BOT] ":"")+victim;
            var notice=new MatchNotice {Line=who+" killed "+whom,Victim=whom,Seat=seat,Time=combatTime};
            Array.Copy(recentEliminations,0,recentEliminations,1,recentEliminations.Length-1);
            recentEliminations[0]=notice;
            if(seat>=0) killConfirmations[seat]=notice;
        }

        private void DrawMatchFeed(Graphics g,Rectangle view,int seat)
        {
            int w=Math.Min(view.Width-20,splitScreenActive?259:306);
            float y=view.Y+view.Height*.40f;
            for(int i=0;i<4;i++)
            {
                var row=recentEliminations[i];
                if(row.Line==null || combatTime-row.Time>=5) break;
                var rect=new RectangleF(view.X+9,y,w,17);
                g.FillRectangle(drawCache.Brush(Color.FromArgb(172,10,13,18)),rect);
                DrawClippedText(g," "+row.Line,drawCache.Font(splitScreenActive?8f:9f,FontStyle.Bold),
                    drawCache.Brush(row.Seat==seat ? HtmlGold() : HtmlText()),rect,StringAlignment.Near);
                y+=18;
            }
            var k=killConfirmations[seat];
            if(k.Line==null || combatTime-k.Time>=1.65) return;
            var banner=new RectangleF(view.X+view.Width*.08f,view.Y+view.Height*.64f,view.Width*.84f,34);
            var font=drawCache.Font(splitScreenActive?14f:19f,FontStyle.Bold);
            string text="YOU KILLED  "+k.Victim;
            banner.Offset(1,2);
            DrawClippedText(g,text,font,drawCache.Brush(Color.Black),banner,StringAlignment.Center);
            banner.Offset(-1,-2);
            DrawClippedText(g,text,font,drawCache.Brush(Color.FromArgb(255,62,58)),banner,StringAlignment.Center);
        }
    }
}
