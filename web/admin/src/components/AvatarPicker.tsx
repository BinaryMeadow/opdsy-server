import type { ReactNode } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { Avatar } from './Avatar';
import { AVATAR_IDS } from './avatarArt';
import styles from './AvatarPicker.module.css';

interface AvatarPickerProps {
  value: string;
  name: string;
  onChange: (value: string) => void;
}

export function AvatarPicker({ value, name, onChange }: AvatarPickerProps): ReactNode {
  const { t } = useTranslation();
  const group = useId();
  const hint = useId();
  const options = ['', ...AVATAR_IDS];
  return (
    <fieldset className={styles.root} aria-describedby={hint}>
      <legend className={styles.legend}>{t('users.avatar')}</legend>
      <p id={hint} className={styles.hint}>
        {t('users.avatarHint')}
      </p>
      <div className={styles.grid}>
        {options.map((option) => {
          const label = option === '' ? t('avatars.none') : t(`avatars.${option}`);
          return (
            <label key={option || 'none'} className={styles.option} title={label}>
              <input
                type="radio"
                className={styles.input}
                name={group}
                value={option}
                checked={value === option}
                aria-label={label}
                onChange={() => {
                  onChange(option);
                }}
              />
              <Avatar avatar={option} name={name} className={styles.avatar} />
            </label>
          );
        })}
      </div>
    </fieldset>
  );
}
