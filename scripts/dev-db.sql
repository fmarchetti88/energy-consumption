-- Database e utente per lo sviluppo locale (credenziali di appsettings.Development.json)
CREATE DATABASE IF NOT EXISTS energy_dev CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
CREATE USER IF NOT EXISTS 'energy'@'localhost' IDENTIFIED BY 'energy-dev';
GRANT ALL PRIVILEGES ON energy_dev.* TO 'energy'@'localhost';
FLUSH PRIVILEGES;
