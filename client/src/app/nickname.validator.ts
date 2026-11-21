import { ValidatorFn } from '@angular/forms';

export const nicknameError = 'Use 3–20 letters, numbers or underscores, or leave this blank.';
export const nicknameValidator: ValidatorFn = control => {
  const value = String(control.value ?? '').trim().normalize('NFKC');
  return !value || (value.length >= 3 && value.length <= 20 && /^[\p{L}\p{N}_]+$/u.test(value))
    ? null : { nickname: true };
};
