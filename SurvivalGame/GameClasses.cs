using System.Drawing;

namespace SurvivalGame
{
    public enum ResourceType
    {
        Wood,
        Stone,
        Food
    }

    public class Player
    {
        public float X { get; set; }
        public float Y { get; set; }

        public Rectangle Bounds => new Rectangle((int)X, (int)Y, 20, 20);

        public Player(float x, float y)
        {
            X = x;
            Y = y;
        }

        public void Draw(Graphics g, bool hasWeapon)
        {
            g.FillRectangle(Brushes.Blue, X, Y, 20, 20);
            g.DrawRectangle(Pens.DarkBlue, X, Y, 20, 20);
        }
    }

    public class Resource
    {
        public float X { get; set; }
        public float Y { get; set; }
        public ResourceType Type { get; set; }

        public Rectangle Bounds => new Rectangle((int)X, (int)Y, 15, 15);

        public Resource(float x, float y, ResourceType type)
        {
            X = x;
            Y = y;
            Type = type;
        }

        public void Draw(Graphics g)
        {
            Brush brush = Type switch
            {
                ResourceType.Wood => Brushes.Brown,
                ResourceType.Stone => Brushes.Gray,
                ResourceType.Food => Brushes.Red,
                _ => Brushes.White
            };

            g.FillEllipse(brush, X, Y, 15, 15);
            g.DrawEllipse(Pens.Black, X, Y, 15, 15);
        }
    }

    public class Enemy
    {
        public float X { get; set; }
        public float Y { get; set; }

        public Rectangle Bounds => new Rectangle((int)X, (int)Y, 15, 15);

        public Enemy(float x, float y)
        {
            X = x;
            Y = y;
        }

        public void Draw(Graphics g, bool isActive)
        {
            if (isActive)
            {
                g.FillEllipse(Brushes.Red, X, Y, 15, 15);
                g.DrawEllipse(Pens.DarkRed, X, Y, 15, 15);
            }
            else
            {
                g.FillEllipse(Brushes.LightGray, X, Y, 15, 15);
                g.DrawEllipse(Pens.Gray, X, Y, 15, 15);
            }
        }
    }
}