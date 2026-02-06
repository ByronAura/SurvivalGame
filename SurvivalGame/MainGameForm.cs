using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace SurvivalGame
{
    public partial class MainGameForm : Form
    {
        private Player player;
        private List<Resource> resources;
        private List<Enemy> enemies;
        private List<Weapon> weapons;
        private Random random;
        private Timer gameTimer;
        private Bitmap buffer;
        private Graphics bufferGraphics;

        // Game world
        private RectangleF worldBounds;
        private PointF baseCenter;
        private const float baseRadius = 100f;
        private float mapExpansion = 0f;
        private const float maxMapExpansion = 500f;

        // Game stats
        private int dayCount = 1;
        private float timeOfDay = 6f;
        private bool isNight = false;

        // Resources
        private int wood = 50; // Start with some wood
        private int stone = 20;
        private int food = 10;
        private int health = 100;
        private int stamina = 100;

        // Campfire
        private float campfireFuel = 100f;
        private const float maxCampfireFuel = 200f;

        // Weapons
        private Weapon currentWeapon;
        private bool hasWeapon = false;
        private float attackCooldown = 0f;

        // Controls
        private bool wPressed, aPressed, sPressed, dPressed;
        private bool spacePressed;

        // Pause & name-entry / leaderboard
        private bool isPaused = false;
        private bool enteringName = false;
        private List<LeaderboardEntry> leaderboard = new List<LeaderboardEntry>();
        private Panel leaderboardPanel;

        public MainGameForm()
        {
            InitializeComponent();
            InitializeGame();
            SetupTimer();
            this.DoubleBuffered = true;
            this.KeyPreview = true;
        }

        private void InitializeGame()
        {
            // Initialize world
            worldBounds = new RectangleF(-200, -200, 800, 600);
            baseCenter = new PointF(400, 300);

            // Initialize player at base
            player = new Player(baseCenter.X, baseCenter.Y);

            resources = new List<Resource>();
            enemies = new List<Enemy>();
            weapons = new List<Weapon>();
            random = new Random();

            // Create initial resources near base
            for (int i = 0; i < 15; i++)
            {
                float angle = (float)(random.NextDouble() * Math.PI * 2);
                float distance = baseRadius + 50 + random.Next(50, 150);
                float x = baseCenter.X + (float)Math.Cos(angle) * distance;
                float y = baseCenter.Y + (float)Math.Sin(angle) * distance;

                resources.Add(new Resource(
                    x, y,
                    (ResourceType)random.Next(0, 3)
                ));
            }

            // Create initial enemies outside safe zone
            for (int i = 0; i < 8; i++)
            {
                float angle = (float)(random.NextDouble() * Math.PI * 2);
                float distance = baseRadius + 200 + random.Next(0, 100);
                float x = baseCenter.X + (float)Math.Cos(angle) * distance;
                float y = baseCenter.Y + (float)Math.Sin(angle) * distance;

                enemies.Add(new Enemy(x, y));
            }

            // Create some weapon drops
            for (int i = 0; i < 3; i++)
            {
                float angle = (float)(random.NextDouble() * Math.PI * 2);
                float distance = baseRadius + 150 + random.Next(50, 200);
                float x = baseCenter.X + (float)Math.Cos(angle) * distance;
                float y = baseCenter.Y + (float)Math.Sin(angle) * distance;

                weapons.Add(new Weapon(x, y, (WeaponType)i));
            }

            // Setup double buffering
            buffer = new Bitmap(ClientSize.Width, ClientSize.Height);
            bufferGraphics = Graphics.FromImage(buffer);

            // Initialize campfire
            campfireFuel = 100f;

            // Setup leaderboard panel
            CreateLeaderboardPanel();
        }

        private void SetupTimer()
        {
            gameTimer = new Timer();
            gameTimer.Interval = 16; // ~60 FPS
            gameTimer.Tick += GameLoop;
            gameTimer.Start();
        }

        private void GameLoop(object sender, EventArgs e)
        {
            // If entering name UI is up, freeze updates
            if (enteringName)
            {
                // Still draw so the user sees frozen game behind dialog (dialog will be modal)
                DrawGame();
                DrawPausedOverlay("ENTER NAME");
                return;
            }

            // If paused, draw paused overlay but don't update game world
            if (isPaused)
            {
                DrawGame();
                DrawPausedOverlay();
                return;
            }

            // Update
            UpdatePlayer();
            UpdateEnemies();
            UpdateTime();
            UpdateCampfire();
            UpdateAttack();
            CheckCollisions();

            // Draw
            DrawGame();

            // Update UI
            UpdateStats();
        }

        private void UpdatePlayer()
        {
            // Movement
            float moveSpeed = hasWeapon ? 2.5f : 3f; // Slower with weapon

            if (!isPaused && !enteringName)
            {
                if (wPressed) player.Y -= moveSpeed;
                if (sPressed) player.Y += moveSpeed;
                if (aPressed) player.X -= moveSpeed;
                if (dPressed) player.X += moveSpeed;
            }

            // Keep player in world bounds (expands as map grows)
            float currentBound = mapExpansion;
            player.X = Math.Max(-currentBound, Math.Min(worldBounds.Width + currentBound, player.X));
            player.Y = Math.Max(-currentBound, Math.Min(worldBounds.Height + currentBound, player.Y));

            // Regenerate stamina
            if (stamina < 100 && !(wPressed || aPressed || sPressed || dPressed))
            {
                stamina += 0.5f;
            }

            // Update attack cooldown
            if (attackCooldown > 0)
            {
                attackCooldown -= 0.5f;
            }
        }

        private void UpdateEnemies()
        {
            foreach (var enemy in enemies.ToList())
            {
                // Calculate distance to base
                float dxToBase = baseCenter.X - enemy.X;
                float dyToBase = baseCenter.Y - enemy.Y;
                float distanceToBase = (float)Math.Sqrt(dxToBase * dxToBase + dyToBase * dyToBase);

                // Enemies won't enter base
                if (distanceToBase < baseRadius + 20)
                {
                    // Push enemy away from base
                    enemy.X -= (dxToBase / distanceToBase) * 2f;
                    enemy.Y -= (dyToBase / distanceToBase) * 2f;
                    continue;
                }

                // Move toward player if at night and player is outside base
                if (isNight && distanceToBase > baseRadius)
                {
                    float dx = player.X - enemy.X;
                    float dy = player.Y - enemy.Y;
                    float distance = (float)Math.Sqrt(dx * dx + dy * dy);

                    if (distance > 0 && distance < 400)
                    {
                        enemy.X += (dx / distance) * 1.5f;
                        enemy.Y += (dy / distance) * 1.5f;
                    }
                }

                // Random wandering during day
                else if (!isNight)
                {
                    if (random.Next(100) < 5) // 5% chance to change direction
                    {
                        enemy.TargetX = enemy.X + random.Next(-50, 51);
                        enemy.TargetY = enemy.Y + random.Next(-50, 51);
                    }

                    // Move toward target
                    float dx = enemy.TargetX - enemy.X;
                    float dy = enemy.TargetY - enemy.Y;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);

                    if (dist > 10)
                    {
                        enemy.X += (dx / dist) * 0.5f;
                        enemy.Y += (dy / dist) * 0.5f;
                    }
                }
            }
        }

        private void UpdateTime()
        {
            timeOfDay += 0.016f;
            if (timeOfDay >= 24)
            {
                timeOfDay = 0;
                dayCount++;
                SpawnNewResources();
            }

            isNight = timeOfDay < 6 || timeOfDay > 18;
        }

        private void UpdateCampfire()
        {
            // Campfire consumes fuel over time
            if (isNight)
            {
                campfireFuel -= 0.1f;
                if (campfireFuel < 0) campfireFuel = 0;
            }

            // Campfire provides light radius based on fuel
            float lightRadius = baseRadius + (campfireFuel / maxCampfireFuel) * 100f;

            // Update UI
            lblCampfire.Text = $"Campfire: {campfireFuel:0}/{maxCampfireFuel}";

            // If campfire is out at night, player takes damage
            if (isNight && campfireFuel <= 0)
            {
                health -= 0.5f;
                if (health <= 0) GameOver();
            }
        }

        private void UpdateAttack()
        {
            if (spacePressed && hasWeapon && attackCooldown <= 0)
            {
                // Attack enemies in range
                foreach (var enemy in enemies.ToList())
                {
                    float dx = enemy.X - player.X;
                    float dy = enemy.Y - player.Y;
                    float distance = (float)Math.Sqrt(dx * dx + dy * dy);

                    if (distance < currentWeapon.Range)
                    {
                        // Remove enemy
                        enemies.Remove(enemy);

                        // Drop loot
                        for (int i = 0; i < 3; i++)
                        {
                            resources.Add(new Resource(
                                enemy.X + random.Next(-20, 21),
                                enemy.Y + random.Next(-20, 21),
                                (ResourceType)random.Next(0, 3)
                            ));
                        }
                        break;
                    }
                }

                attackCooldown = currentWeapon.Cooldown;
                stamina -= 10;
                if (stamina < 0) stamina = 0;
            }
        }

        private void SpawnNewResources()
        {
            // Spawn new resources at the edge of explored area
            for (int i = 0; i < 8; i++)
            {
                float angle = (float)(random.NextDouble() * Math.PI * 2);
                float distance = baseRadius + 200 + mapExpansion + random.Next(0, 100);
                float x = baseCenter.X + (float)Math.Cos(angle) * distance;
                float y = baseCenter.Y + (float)Math.Sin(angle) * distance;

                resources.Add(new Resource(x, y, (ResourceType)random.Next(0, 3)));
            }

            // Spawn new enemies
            for (int i = 0; i < 3; i++)
            {
                float angle = (float)(random.NextDouble() * Math.PI * 2);
                float distance = baseRadius + 250 + mapExpansion + random.Next(0, 100);
                float x = baseCenter.X + (float)Math.Cos(angle) * distance;
                float y = baseCenter.Y + (float)Math.Sin(angle) * distance;

                enemies.Add(new Enemy(x, y));
            }
        }

        private void CheckCollisions()
        {
            // Check resource collisions
            for (int i = resources.Count - 1; i >= 0; i--)
            {
                var resource = resources[i];
                if (player.Bounds.IntersectsWith(resource.Bounds))
                {
                    CollectResource(resource.Type);
                    resources.RemoveAt(i);
                }
            }

            // Check weapon collisions
            for (int i = weapons.Count - 1; i >= 0; i--)
            {
                var weapon = weapons[i];
                if (player.Bounds.IntersectsWith(weapon.Bounds))
                {
                    currentWeapon = weapon;
                    hasWeapon = true;
                    weapons.RemoveAt(i);
                    MessageBox.Show($"You found a {weapon.Type}!");
                }
            }

            // Check enemy collisions
            foreach (var enemy in enemies)
            {
                if (player.Bounds.IntersectsWith(enemy.Bounds))
                {
                    // Check if player is in base
                    float dx = player.X - baseCenter.X;
                    float dy = player.Y - baseCenter.Y;
                    float distanceToBase = (float)Math.Sqrt(dx * dx + dy * dy);

                    // Only take damage if outside base
                    if (distanceToBase > baseRadius)
                    {
                        health -= hasWeapon ? 1 : 3; // Less damage with weapon
                        if (health <= 0) GameOver();
                    }
                }
            }
        }

        private void CollectResource(ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood:
                    wood += 5;
                    break;
                case ResourceType.Stone:
                    stone += 3;
                    break;
                case ResourceType.Food:
                    food += 2;
                    break;
            }
            stamina -= 5;
            if (stamina < 0) stamina = 0;
        }

        private void DrawGame()
        {
            // Clear buffer
            bufferGraphics.Clear(isNight ? Color.DarkBlue : Color.SkyBlue);

            // Setup transformation for world view
            GraphicsState state = bufferGraphics.Save();

            // Center view on player
            float viewX = ClientSize.Width / 2 - player.X;
            float viewY = ClientSize.Height / 2 - player.Y;
            bufferGraphics.TranslateTransform(viewX, viewY);

            // Draw ground with gradient based on exploration
            DrawGround();

            // Draw base
            DrawBase();

            // Draw campfire light radius
            if (isNight && campfireFuel > 0)
            {
                float lightRadius = baseRadius + (campfireFuel / maxCampfireFuel) * 100f;
                using (var lightBrush = new SolidBrush(Color.FromArgb(30, 255, 255, 200)))
                {
                    bufferGraphics.FillEllipse(lightBrush,
                        baseCenter.X - lightRadius,
                        baseCenter.Y - lightRadius,
                        lightRadius * 2,
                        lightRadius * 2);
                }
            }

            // Draw resources
            foreach (var resource in resources)
            {
                resource.Draw(bufferGraphics);
            }

            // Draw weapons
            foreach (var weapon in weapons)
            {
                weapon.Draw(bufferGraphics);
            }

            // Draw enemies
            foreach (var enemy in enemies)
            {
                enemy.Draw(bufferGraphics, isNight);
            }

            // Draw player
            // Replace this line in CheckCollisions method:
            // if (player.Bounds.IntersectsWith(weapon.Bounds))

            // With this:
            if (player.Bounds.IntersectsWith(Rectangle.Round(weapon.Bounds)))
                // Replace this incorrect block in DrawGame method:
                // if (player.Bounds.IntersectsWith(Rectangle.Round(weapon.Bounds)))
                //     player.Draw(bufferGraphics, hasWeapon);

                // With this correct usage:
                player.Draw(bufferGraphics, hasWeapon);

            // Restore graphics state
            bufferGraphics.Restore(state);

            // Draw minimap
            DrawMinimap();

            // Draw leaderboard (off-screen buffer)
            DrawLeaderboardToBuffer();

            // Draw to screen
            using (var g = CreateGraphics())
            {
                g.DrawImage(buffer, 0, 0);
            }
        }

        private void DrawGround()
        {
            // Draw explored area
            float exploredRadius = baseRadius + mapExpansion;
            RectangleF exploredRect = new RectangleF(
                baseCenter.X - exploredRadius,
                baseCenter.Y - exploredRadius,
                exploredRadius * 2,
                exploredRadius * 2);

            // Create gradient for explored area
            using (var exploredBrush = new LinearGradientBrush(
                exploredRect,
                isNight ? Color.DarkGreen : Color.ForestGreen,
                isNight ? Color.DarkOliveGreen : Color.OliveDrab,
                45f))
            {
                bufferGraphics.FillEllipse(exploredBrush, exploredRect);
            }

            // Draw unexplored area (darker)
            float worldSize = Math.Max(worldBounds.Width, worldBounds.Height) + mapExpansion * 2;
            RectangleF worldRect = new RectangleF(
                baseCenter.X - worldSize / 2,
                baseCenter.Y - worldSize / 2,
                worldSize,
                worldSize);

            using (var unexploredBrush = new SolidBrush(isNight ? Color.FromArgb(100, 20, 20, 20) : Color.FromArgb(100, 50, 50, 50)))
            {
                bufferGraphics.FillEllipse(unexploredBrush, worldRect);
                bufferGraphics.FillEllipse(new LinearGradientBrush(worldRect, isNight ? Color.DarkGreen : Color.ForestGreen, isNight ? Color.DarkOliveGreen : Color.OliveDrab, 45f), exploredRect); // Overlay explored area
            }
        }

        private void DrawBase()
        {
            // Draw base circle
            bufferGraphics.DrawEllipse(Pens.Gold,
                baseCenter.X - baseRadius,
                baseCenter.Y - baseRadius,
                baseRadius * 2,
                baseRadius * 2);

            // Draw base structures
            bufferGraphics.FillRectangle(Brushes.SaddleBrown,
                baseCenter.X - 40, baseCenter.Y - 30, 80, 60); // Main hut

            // Draw campfire at center
            float campfireSize = 20 + (campfireFuel / maxCampfireFuel) * 10f;
            bufferGraphics.FillEllipse(Brushes.OrangeRed,
                baseCenter.X - campfireSize / 2,
                baseCenter.Y - campfireSize / 2,
                campfireSize,
                campfireSize);

            // Draw campfire flames
            if (campfireFuel > 0)
            {
                bufferGraphics.FillEllipse(Brushes.Yellow,
                    baseCenter.X - campfireSize / 3,
                    baseCenter.Y - campfireSize / 3,
                    campfireSize * 0.66f,
                    campfireSize * 0.66f);
            }
        }

        private void DrawMinimap()
        {
            int minimapSize = 150;
            int minimapX = ClientSize.Width - minimapSize - 20;
            int minimapY = 20;

            // Draw minimap background
            bufferGraphics.FillEllipse(Brushes.Black,
                minimapX - 5, minimapY - 5, minimapSize + 10, minimapSize + 10);
            bufferGraphics.FillEllipse(Brushes.DarkGray,
                minimapX, minimapY, minimapSize, minimapSize);

            // Calculate minimap scale
            float worldSize = Math.Max(worldBounds.Width, worldBounds.Height) + mapExpansion * 2;
            float scale = minimapSize / worldSize;

            // Draw explored area on minimap
            float exploredRadius = (baseRadius + mapExpansion) * scale;
            bufferGraphics.FillEllipse(Brushes.ForestGreen,
                minimapX + minimapSize / 2 - exploredRadius,
                minimapY + minimapSize / 2 - exploredRadius,
                exploredRadius * 2,
                exploredRadius * 2);

            // Draw base on minimap
            float baseRadiusScaled = baseRadius * scale;
            bufferGraphics.FillEllipse(Brushes.Gold,
                minimapX + minimapSize / 2 - baseRadiusScaled,
                minimapY + minimapSize / 2 - baseRadiusScaled,
                baseRadiusScaled * 2,
                baseRadiusScaled * 2);

            // Draw player on minimap
            float playerX = minimapX + minimapSize / 2 + (player.X - baseCenter.X) * scale;
            float playerY = minimapY + minimapSize / 2 + (player.Y - baseCenter.Y) * scale;
            bufferGraphics.FillEllipse(Brushes.Blue,
                playerX - 3, playerY - 3, 6, 6);

            // Draw enemies on minimap
            foreach (var enemy in enemies)
            {
                float enemyX = minimapX + minimapSize / 2 + (enemy.X - baseCenter.X) * scale;
                float enemyY = minimapY + minimapSize / 2 + (enemy.Y - baseCenter.Y) * scale;

                if (Math.Abs(enemyX - minimapX) < minimapSize && Math.Abs(enemyY - minimapY) < minimapSize)
                {
                    bufferGraphics.FillEllipse(isNight ? Brushes.Red : Brushes.Gray,
                        enemyX - 2, enemyY - 2, 4, 4);
                }
            }

            // Draw minimap border
            bufferGraphics.DrawEllipse(Pens.White, minimapX, minimapY, minimapSize, minimapSize);

            // Draw compass
            bufferGraphics.DrawString("N", new Font("Arial", 10), Brushes.White,
                minimapX + minimapSize / 2 - 5, minimapY + 5);
        }

        private void DrawLeaderboardToBuffer()
        {
            // Draw a small leaderboard onto the buffer (top-right corner)
            int width = 220;
            int height = 140;
            int x = ClientSize.Width - width - 20;
            int y = 190;

            using (var bg = new SolidBrush(Color.FromArgb(200, 20, 20, 20)))
            {
                bufferGraphics.FillRectangle(bg, x, y, width, height);
            }
            bufferGraphics.DrawRectangle(Pens.White, x, y, width, height);

            bufferGraphics.DrawString("Leaderboard", new Font("Arial", 12, FontStyle.Bold), Brushes.White, x + 8, y + 6);

            int startY = y + 30;
            int idx = 0;
            foreach (var entry in leaderboard.OrderByDescending(l => l.Score).Take(5))
            {
                string line = $"{idx + 1}. {entry.Name} - {entry.Score}d";
                bufferGraphics.DrawString(line, new Font("Arial", 10), Brushes.White, x + 8, startY + idx * 22);
                idx++;
            }
            if (idx == 0)
            {
                bufferGraphics.DrawString("No entries", new Font("Arial", 10), Brushes.White, x + 8, startY);
            }
        }

        private void DrawPausedOverlay(string title = "PAUSED")
        {
            using (var g = CreateGraphics())
            {
                // Semi-transparent overlay
                using (var overlay = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                {
                    g.FillRectangle(overlay, 0, 0, ClientSize.Width, ClientSize.Height);
                }

                // Draw paused text
                var font = new Font("Arial", 48, FontStyle.Bold);
                var textSize = g.MeasureString(title, font);
                float tx = (ClientSize.Width - textSize.Width) / 2;
                float ty = (ClientSize.Height - textSize.Height) / 2;
                g.DrawString(title, font, Brushes.White, tx, ty);

                // Small hint
                var hintFont = new Font("Arial", 12);
                string hint = "Press P to resume | Press Alt to enter name";
                var hintSize = g.MeasureString(hint, hintFont);
                g.DrawString(hint, hintFont, Brushes.White, (ClientSize.Width - hintSize.Width) / 2, ty + textSize.Height + 10);
            }
        }

        private void UpdateStats()
        {
            lblDay.Text = $"Day: {dayCount}";
            lblTime.Text = $"Time: {timeOfDay:0.00}";
            lblWood.Text = $"Wood: {wood}";
            lblStone.Text = $"Stone: {stone}";
            lblFood.Text = $"Food: {food}";
            lblHealth.Text = $"Health: {(int)health}";
            lblStamina.Text = $"Stamina: {(int)stamina}";
            lblMapExp.Text = $"Explored: {mapExpansion:0}/{maxMapExpansion}";
            lblWeapon.Text = hasWeapon ? $"Weapon: {currentWeapon.Type}" : "Weapon: None";

            // Auto-eat if health is low
            if (health < 30 && food > 0)
            {
                food--;
                health += 20;
                if (health > 100) health = 100;
            }
        }

        private void GameOver()
        {
            gameTimer.Stop();
            MessageBox.Show($"Game Over! You survived {dayCount} days.");
            // Optionally, offer to add to leaderboard automatically at game over:
            // ShowNamePrompt(); // Uncomment if desired after Game Over
            InitializeGame();
            gameTimer.Start();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            // If entering name, ignore other keys
            if (enteringName) return;

            // Pause toggle
            if (e.KeyCode == Keys.P)
            {
                TogglePause();
                return;
            }

            // Alt key pressed (Menu) - open name prompt
            if (e.KeyCode == Keys.Menu)
            {
                // Start the prompt (this will set enteringName and pause the game while dialog is active)
                ShowNamePrompt();
                return;
            }

            // If paused, ignore movement/attacks
            if (isPaused) return;

            switch (e.KeyCode)
            {
                case Keys.W: wPressed = true; break;
                case Keys.A: aPressed = true; break;
                case Keys.S: sPressed = true; break;
                case Keys.D: dPressed = true; break;
                case Keys.Space: spacePressed = true; break;
                case Keys.E:
                    // Expand map with wood
                    if (wood >= 20 && mapExpansion < maxMapExpansion)
                    {
                        wood -= 20;
                        mapExpansion += 50f;
                        campfireFuel += 20;
                        if (campfireFuel > maxCampfireFuel) campfireFuel = maxCampfireFuel;
                    }
                    break;
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (enteringName || isPaused) return;

            switch (e.KeyCode)
            {
                case Keys.W: wPressed = false; break;
                case Keys.A: aPressed = false; break;
                case Keys.S: sPressed = false; break;
                case Keys.D: dPressed = false; break;
                case Keys.Space: spacePressed = false; break;
            }
        }

        private void TogglePause()
        {
            isPaused = !isPaused;
        }

        private void ShowNamePrompt()
        {
            // Save paused state to restore after prompt if needed
            bool wasPaused = isPaused;

            // Pause the game and prevent input
            isPaused = true;
            enteringName = true;

            // Draw a final frame with overlay before showing modal dialog
            DrawGame();
            DrawPausedOverlay("ENTER NAME");

            using (var prompt = new InputPromptForm("Enter your username", "Name:"))
            {
                var dr = prompt.ShowDialog(this);
                if (dr == DialogResult.OK)
                {
                    string name = prompt.Value?.Trim();
                    if (!string.IsNullOrEmpty(name))
                    {
                        AddLeaderboardEntry(name, dayCount);
                        MessageBox.Show($"Added {name} to leaderboard with {dayCount} days survived.");
                    }
                }
            }

            enteringName = false;
            // Restore previous paused state (if it was false before prompt, resume)
            isPaused = wasPaused;
        }

        private void AddLeaderboardEntry(string name, int score)
        {
            leaderboard.Add(new LeaderboardEntry { Name = name, Score = score });
            leaderboard = leaderboard.OrderByDescending(l => l.Score).Take(20).ToList();
            RefreshLeaderboardPanel();
        }

        private void CreateLeaderboardPanel()
        {
            leaderboardPanel = new Panel();
            leaderboardPanel.Size = new Size(220, 140);
            leaderboardPanel.Location = new Point(ClientSize.Width - leaderboardPanel.Width - 20, 190);
            leaderboardPanel.BackColor = Color.FromArgb(200, 20, 20, 20);
            leaderboardPanel.BorderStyle = BorderStyle.FixedSingle;
            leaderboardPanel.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            this.Controls.Add(leaderboardPanel);
            RefreshLeaderboardPanel();
        }

        private void RefreshLeaderboardPanel()
        {
            if (leaderboardPanel == null) return;
            leaderboardPanel.Controls.Clear();

            Label title = new Label();
            title.Text = "Leaderboard";
            title.ForeColor = Color.White;
            title.Font = new Font("Arial", 12, FontStyle.Bold);
            title.Location = new Point(8, 6);
            title.AutoSize = true;
            leaderboardPanel.Controls.Add(title);

            int y = 32;
            int idx = 0;
            foreach (var entry in leaderboard.OrderByDescending(l => l.Score).Take(5))
            {
                var lbl = new Label();
                lbl.Text = $"{idx + 1}. {entry.Name} - {entry.Score}d";
                lbl.ForeColor = Color.White;
                lbl.Location = new Point(8, y + idx * 22);
                lbl.AutoSize = true;
                leaderboardPanel.Controls.Add(lbl);
                idx++;
            }

            if (idx == 0)
            {
                var none = new Label();
                none.Text = "No entries";
                none.ForeColor = Color.White;
                none.Location = new Point(8, 32);
                none.AutoSize = true;
                leaderboardPanel.Controls.Add(none);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (buffer != null)
            {
                buffer = new Bitmap(ClientSize.Width, ClientSize.Height);
                bufferGraphics = Graphics.FromImage(buffer);
            }

            // Keep leaderboard anchored
            if (leaderboardPanel != null)
            {
                leaderboardPanel.Location = new Point(ClientSize.Width - leaderboardPanel.Width - 20, 190);
            }
        }

        private void InitializeComponent()
        {
            // UI Controls
            lblDay = new Label();
            lblTime = new Label();
            lblWood = new Label();
            lblStone = new Label();
            lblFood = new Label();
            lblHealth = new Label();
            lblStamina = new Label();
            lblCampfire = new Label();
            lblMapExp = new Label();
            lblWeapon = new Label();
            btnAddFuel = new Button();
            btnCraftWeapon = new Button();

            // Stats Panel
            Panel statsPanel = new Panel();
            statsPanel.BackColor = Color.FromArgb(220, 30, 30, 30);
            statsPanel.Size = new Size(200, 280);
            statsPanel.Location = new Point(10, 10);

            // Setup labels
            SetupLabel(lblDay, "Day: 1", 0);
            SetupLabel(lblTime, "Time: 6:00", 1);
            SetupLabel(lblWood, "Wood: 50", 2);
            SetupLabel(lblStone, "Stone: 20", 3);
            SetupLabel(lblFood, "Food: 10", 4);
            SetupLabel(lblHealth, "Health: 100", 5);
            SetupLabel(lblStamina, "Stamina: 100", 6);
            SetupLabel(lblCampfire, "Campfire: 100/200", 7);
            SetupLabel(lblMapExp, "Explored: 0/500", 8);
            SetupLabel(lblWeapon, "Weapon: None", 9);

            // Add fuel button
            btnAddFuel.Text = "Add Wood to Campfire (10)";
            btnAddFuel.Size = new Size(180, 30);
            btnAddFuel.Location = new Point(10, 200);
            btnAddFuel.Click += BtnAddFuel_Click;

            // Craft weapon button
            btnCraftWeapon.Text = "Craft Spear (20 wood, 10 stone)";
            btnCraftWeapon.Size = new Size(180, 30);
            btnCraftWeapon.Location = new Point(10, 235);
            btnCraftWeapon.Click += BtnCraftWeapon_Click;

            // Add controls
            statsPanel.Controls.AddRange(new Control[] {
                lblDay, lblTime, lblWood, lblStone, lblFood,
                lblHealth, lblStamina, lblCampfire, lblMapExp,
                lblWeapon, btnAddFuel, btnCraftWeapon
            });

            this.Controls.Add(statsPanel);

            // Instructions label
            Label lblInstructions = new Label();
            lblInstructions.Text = "WASD: Move | Space: Attack | E: Expand Map (20 wood) | P: Pause | Alt: Enter Name";
            lblInstructions.ForeColor = Color.White;
            lblInstructions.BackColor = Color.FromArgb(150, 0, 0, 0);
            lblInstructions.AutoSize = true;
            lblInstructions.Location = new Point(220, 10);
            this.Controls.Add(lblInstructions);

            // Form settings
            this.Text = "Survival Game - Base Defense";
            this.ClientSize = new Size(1000, 700);
            this.BackColor = Color.Black;
        }

        private void SetupLabel(Label label, string text, int index)
        {
            label.Text = text;
            label.ForeColor = Color.White;
            label.AutoSize = true;
            label.Location = new Point(10, 10 + index * 20);
        }

        private void BtnAddFuel_Click(object sender, EventArgs e)
        {
            if (wood >= 10)
            {
                wood -= 10;
                campfireFuel += 30;
                if (campfireFuel > maxCampfireFuel) campfireFuel = maxCampfireFuel;
            }
            else
            {
                MessageBox.Show("Need 10 wood to add fuel!");
            }
        }

        private void BtnCraftWeapon_Click(object sender, EventArgs e)
        {
            if (wood >= 20 && stone >= 10 && !hasWeapon)
            {
                wood -= 20;
                stone -= 10;
                currentWeapon = new Weapon(player.X, player.Y, WeaponType.Spear);
                hasWeapon = true;
                MessageBox.Show("You crafted a Spear! Use SPACE to attack.");
            }
            else if (hasWeapon)
            {
                MessageBox.Show("You already have a weapon!");
            }
            else
            {
                MessageBox.Show("Need 20 wood and 10 stone to craft a spear!");
            }
        }

        // UI Controls
        private Label lblDay;
        private Label lblTime;
        private Label lblWood;
        private Label lblStone;
        private Label lblFood;
        private Label lblHealth;
        private Label lblStamina;
        private Label lblCampfire;
        private Label lblMapExp;
        private Label lblWeapon;
        private Button btnAddFuel;
        private Button btnCraftWeapon;
        private object weapon;

        // Minimal leaderboard entry type
        private class LeaderboardEntry
        {
            public string Name { get; set; }
            public int Score { get; set; } // days survived
        }
    }

    // --- Supporting types (Weapon, WeaponType) ---

    internal enum WeaponType
    {
        Spear,
        // Add other weapon types as needed
    }

    internal class Weapon
    {
        private float x;
        private float y;
        private WeaponType type;

        public Weapon(float x, float y, WeaponType type)
        {
            this.x = x;
            this.y = y;
            this.type = type;
        }

        public WeaponType Type => type;

        // Provide defaults for range and cooldown for demo purposes
        public float Range
        {
            get
            {
                return type switch
                {
                    WeaponType.Spear => 40f,
                    _ => 30f
                };
            }
        }

        public float Cooldown
        {
            get
            {
                return type switch
                {
                    WeaponType.Spear => 30f,
                    _ => 20f
                };
            }
        }

        public RectangleF Bounds => new RectangleF(x - 8, y - 8, 16, 16);

        public void Draw(Graphics g)
        {
            var color = type == WeaponType.Spear ? Brushes.Silver : Brushes.Gray;
            g.FillEllipse(color, x - 6, y - 6, 12, 12);
        }
    }

    // --- Simple input dialog used to enter username ---
    internal class InputPromptForm : Form
    {
        private TextBox textBox;
        private Button btnOk;
        private Button btnCancel;
        public string Value => textBox.Text;

        public InputPromptForm(string title, string label)
        {
            this.Text = title;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.ClientSize = new Size(360, 120);
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;

            var lbl = new Label();
            lbl.Text = label;
            lbl.Location = new Point(10, 10);
            lbl.AutoSize = true;
            this.Controls.Add(lbl);

            textBox = new TextBox();
            textBox.Location = new Point(10, 35);
            textBox.Width = 335;
            this.Controls.Add(textBox);

            btnOk = new Button();
            btnOk.Text = "OK";
            btnOk.Location = new Point(190, 70);
            btnOk.DialogResult = DialogResult.OK;
            this.Controls.Add(btnOk);

            btnCancel = new Button();
            btnCancel.Text = "Cancel";
            btnCancel.Location = new Point(275, 70);
            btnCancel.DialogResult = DialogResult.Cancel;
            this.Controls.Add(btnCancel);

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
        }
    }
}