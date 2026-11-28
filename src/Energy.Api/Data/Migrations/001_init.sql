CREATE TABLE IF NOT EXISTS users (
    id INT AUTO_INCREMENT PRIMARY KEY,
    username VARCHAR(100) NOT NULL,
    password_hash VARCHAR(500) NOT NULL,
    created_at DATETIME NOT NULL,
    UNIQUE KEY ux_users_username (username)
) DEFAULT CHARSET = utf8mb4;

CREATE TABLE IF NOT EXISTS meters (
    id INT AUTO_INCREMENT PRIMARY KEY,
    code VARCHAR(30) NOT NULL,
    name VARCHAR(100) NOT NULL,
    unit VARCHAR(10) NOT NULL,
    UNIQUE KEY ux_meters_code (code)
) DEFAULT CHARSET = utf8mb4;

INSERT INTO meters (code, name, unit) VALUES ('gas', 'Metano', 'm3');

CREATE TABLE IF NOT EXISTS meter_readings (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    meter_id INT NOT NULL,
    read_at DATETIME NOT NULL,
    value DECIMAL(12, 3) NOT NULL,
    note VARCHAR(500) NULL,
    created_at DATETIME NOT NULL,
    UNIQUE KEY ux_readings_meter_time (meter_id, read_at),
    CONSTRAINT fk_readings_meter FOREIGN KEY (meter_id) REFERENCES meters (id)
) DEFAULT CHARSET = utf8mb4;

CREATE TABLE IF NOT EXISTS daily_logs (
    log_date DATE PRIMARY KEY,
    showers INT NOT NULL DEFAULT 0,
    fireplace_hours DECIMAL(4, 1) NOT NULL DEFAULT 0,
    split_living_hours DECIMAL(4, 1) NOT NULL DEFAULT 0,
    split_study_hours DECIMAL(4, 1) NOT NULL DEFAULT 0,
    setpoint_day DECIMAL(4, 1) NULL,
    setpoint_night DECIMAL(4, 1) NULL,
    note VARCHAR(500) NULL,
    updated_at DATETIME NOT NULL
) DEFAULT CHARSET = utf8mb4;

CREATE TABLE IF NOT EXISTS weather_daily (
    day DATE PRIMARY KEY,
    t_mean DECIMAL(5, 2) NOT NULL,
    t_min DECIMAL(5, 2) NOT NULL,
    t_max DECIMAL(5, 2) NOT NULL,
    updated_at DATETIME NOT NULL
) DEFAULT CHARSET = utf8mb4;

CREATE TABLE IF NOT EXISTS settings (
    setting_key VARCHAR(100) PRIMARY KEY,
    setting_value TEXT NOT NULL
) DEFAULT CHARSET = utf8mb4;
