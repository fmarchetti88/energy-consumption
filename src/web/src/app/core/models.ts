export type Confidence = 'low' | 'medium' | 'high';
export type Verdict = 'good' | 'bad' | 'neutral' | 'info' | 'warning';
export type Granularity = 'day' | 'week' | 'month';

export interface LoginResponse { token: string; expiresAt: string; username: string; }

export interface Reading {
  id: number;
  readAt: string;
  value: number;
  note: string | null;
  delta: number | null;
  days: number | null;
  perDay: number | null;
}

export interface DailyLog {
  date: string;
  showers: number;
  fireplaceHours: number;
  splitLivingHours: number;
  splitStudyHours: number;
  setpointDay: number | null;
  setpointNight: number | null;
  note: string | null;
}

export interface IntervalInfo {
  from: string;
  to: string;
  days: number;
  gas: number;
  perDay: number;
  expectedPerDay: number | null;
  deltaVsExpectedPct: number | null;
  previousPerDay: number | null;
  tMean: number | null;
  cost: number;
}

export interface EntryResponse { reading: Reading | null; log: DailyLog; interval: IntervalInfo | null; }

export interface Weather { date: string; tMean: number; tMin: number; tMax: number; expectedGas: number | null; }

export interface DaySeries {
  date: string;
  gas: number;
  expected: number | null;
  estimated: boolean;
  tMean: number | null;
  hdd: number;
  showers: number;
  fireplace: number;
  splitLiving: number;
  splitStudy: number;
}

export interface Totals { gas: number; cost: number; hdd: number; gasPerHdd: number | null; days: number; expectedGas: number | null; }

export interface ModelSummary {
  available: boolean;
  intervals: number;
  daysCovered: number;
  r2: number | null;
  baseTemperature: number;
  readingsNeeded: number;
}

export interface Advice {
  id: string;
  title: string;
  verdict: Verdict;
  summary: string;
  detail: string;
  source: 'theory' | 'data';
  confidence: Confidence | null;
  savingPerHour: number | null;
}

export interface Dashboard {
  lastReading: Reading | null;
  lastInterval: IntervalInfo | null;
  today: Weather | null;
  forecast: Weather[];
  thisMonth: Totals;
  last30Days: Totals;
  season: Totals;
  recent: DaySeries[];
  advice: Advice[];
  model: ModelSummary;
  todayLog: DailyLog | null;
  now: string;
}

export interface Period {
  key: string;
  label: string;
  from: string;
  to: string;
  gas: number;
  expected: number | null;
  hdd: number;
  tMean: number | null;
  cost: number;
  estimatedShare: number;
  days: number;
}

export interface Consumption { granularity: Granularity; periods: Period[]; totals: Totals; }

export interface Coefficient { key: string; label: string; value: number; stdError: number; confidence: Confidence; }

export interface Effect {
  key: string;
  title: string;
  description: string;
  value: number | null;
  stdError: number | null;
  confidence: Confidence | null;
  netEurPerHour: number | null;
  daysWithUsage: number;
}

export interface ResidualGroup { label: string; avgResidual: number | null; days: number; }

export interface Analysis {
  model: ModelSummary;
  coefficients: Coefficient[];
  gasPerHdd: number | null;
  gasPerHddPer100M2: number | null;
  baseloadPerDay: number | null;
  gasPerShower: number | null;
  dailyStdError: number | null;
  effects: Effect[];
  fireplaceTimeline: ResidualGroup[];
  splitLivingTimeline: ResidualGroup[];
  signature: { date: string; tMean: number; gas: number; estimated: boolean; fireplace: boolean; split: boolean }[];
  signatureLine: { t: number; gas: number }[];
  heatCosts: { t: number; gas: number; split: number; wood: number }[];
  months: Period[];
}

export interface Settings {
  gasPricePerM3: number;
  electricityPricePerKwh: number;
  woodPricePerKg: number;
  woodKgPerHour: number;
  woodKwhPerKg: number;
  fireplaceEfficiency: number;
  gasUsefulKwhPerM3: number;
  splitScop: number;
  splitLivingKw: number;
  splitStudyKw: number;
  houseAreaM2: number;
  latitude: number;
  longitude: number;
  locationName: string;
  baseTemperature: number | null;
  defaultSetpointDay: number;
  defaultSetpointNight: number;
  nightHours: number;
}
