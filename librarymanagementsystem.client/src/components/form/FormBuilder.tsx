import { Controller, get, useForm } from 'react-hook-form';
import type {
    Control,
    DefaultValues,
    FieldErrors,
    FieldValues,
    Path,
    Resolver,
    UseFormRegister,
} from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import type { ReactNode } from 'react';
import type { z } from 'zod';
import { ImageUploadControl } from './ImageUploadControl.tsx';
import { PasswordInput } from './PasswordInput.tsx';
import { RichTextEditor } from './RichTextEditor.tsx';

export interface FieldOption {
    label: string;
    value: string;
    /** Shown but not choosable (a select keeps showing it when it is the current value). */
    disabled?: boolean;
}

interface BaseField<TValues extends FieldValues> {
    name: Path<TValues>;
    label: string;
    description?: string;
    placeholder?: string;
    /** HTML autocomplete token, e.g. "username" or "new-password". */
    autoComplete?: string;
    disabled?: boolean;
    /** Columns taken on wide screens (the grid has 2). Defaults to 2 for textarea/checkbox/toggle, else 1. */
    span?: 1 | 2;
    /** Extra content under the field, such as a related link. */
    after?: ReactNode;
}

export type FormField<TValues extends FieldValues> =
    | (BaseField<TValues> & {
          type: 'text' | 'email' | 'password' | 'tel' | 'url' | 'date' | 'time' | 'datetime-local';
      })
    | (BaseField<TValues> & { type: 'number'; min?: number; max?: number; step?: number })
    | (BaseField<TValues> & { type: 'textarea'; rows?: number })
    /** Formatted text (bold, lists, links); the value is HTML. */
    | (BaseField<TValues> & { type: 'richText' })
    /** Uploads a picture on selection; the value is the name `upload` returns ('' for none). */
    | (BaseField<TValues> & {
          type: 'image';
          upload: (file: File) => Promise<string>;
          urlFor: (value: string) => string;
          /** Shape and size of the preview; a wide banner when left out. */
          previewClassName?: string;
      })
    | (BaseField<TValues> & { type: 'select' | 'radio'; options: FieldOption[] })
    /** Multiple checkboxes bound to a string[] value. */
    | (BaseField<TValues> & { type: 'checkboxGroup'; options: FieldOption[] })
    | (BaseField<TValues> & { type: 'checkbox' | 'toggle' });

interface FormBuilderProps<TSchema extends z.ZodType<FieldValues, FieldValues>> {
    schema: TSchema;
    fields: FormField<z.input<TSchema>>[];
    defaultValues?: DefaultValues<z.input<TSchema>>;
    onSubmit: (values: z.output<TSchema>) => void | Promise<void>;
    submitLabel?: string;
    /** Auth-page layout: slightly taller text boxes and submit button, the button across the form and formError above the fields. */
    fullWidthSubmit?: boolean;
    onCancel?: () => void;
    cancelLabel?: string;
    /** Clear the form back to its default values after a successful submit. */
    resetOnSubmit?: boolean;
    /** Error from the server (or elsewhere), shown above the buttons, or above the fields with fullWidthSubmit. */
    formError?: string;
}

export function FormBuilder<TSchema extends z.ZodType<FieldValues, FieldValues>>({
    schema,
    fields,
    defaultValues,
    onSubmit,
    submitLabel = 'Submit',
    fullWidthSubmit = false,
    onCancel,
    cancelLabel = 'Cancel',
    resetOnSubmit = false,
    formError,
}: FormBuilderProps<TSchema>) {
    type TInput = z.input<TSchema>;
    const {
        register,
        control,
        handleSubmit,
        reset,
        formState: { errors, isSubmitting },
    } = useForm<TInput, unknown, z.output<TSchema>>({
        // zodResolver can't infer its generics from a generic schema, so state them here.
        resolver: zodResolver(schema) as unknown as Resolver<TInput, unknown, z.output<TSchema>>,
        defaultValues,
    });

    return (
        <form
            noValidate
            // On the auth pages the boxes are as tall as the submit button below.
            className={`flex flex-col gap-4 ${fullWidthSubmit ? '[&_.input]:[--size:calc(var(--size-field,0.25rem)*10+0.4rem)]' : ''}`}
            onSubmit={handleSubmit(async values => {
                await onSubmit(values);
                if (resetOnSubmit) reset();
            })}
        >
            {formError && fullWidthSubmit && (
                <div role="alert" className="alert alert-error alert-soft">
                    {formError}
                </div>
            )}
            <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
                {fields.map(field => (
                    <FieldControl
                        key={field.name}
                        field={field}
                        register={register}
                        control={control}
                        errors={errors}
                    />
                ))}
            </div>
            {formError && !fullWidthSubmit && (
                <div role="alert" className="alert alert-error alert-soft">
                    {formError}
                </div>
            )}
            <div className="flex justify-end gap-2">
                {onCancel && (
                    <button type="button" className="btn btn-ghost" onClick={onCancel}>
                        {cancelLabel}
                    </button>
                )}
                <button type="submit" className={`btn btn-primary ${fullWidthSubmit ? 'flex-1 [--size:calc(var(--size-field,0.25rem)*10+0.4rem)]' : ''}`} disabled={isSubmitting}>
                    {isSubmitting && <span className="loading loading-spinner loading-sm" />}
                    {submitLabel}
                </button>
            </div>
        </form>
    );
}

interface FieldControlProps<TValues extends FieldValues> {
    field: FormField<TValues>;
    register: UseFormRegister<TValues>;
    // The submit-output type is irrelevant to a field, so leave it open.
    control: Control<TValues, unknown, any>;
    errors: FieldErrors<TValues>;
}

function FieldControl<TValues extends FieldValues>({
    field,
    register,
    control: formControl,
    errors,
}: FieldControlProps<TValues>) {
    const id = `field-${field.name}`;
    const error = (get(errors, field.name) as { message?: string } | undefined)?.message;
    const describedBy = error ? `${id}-error` : field.description ? `${id}-description` : undefined;
    const fullWidth = field.span === 2 || (field.span === undefined && ['textarea', 'richText', 'image', 'checkbox', 'toggle'].includes(field.type));
    const errorClass = error ? 'input-error' : '';
    const common = {
        id,
        disabled: field.disabled,
        autoComplete: field.autoComplete,
        'aria-invalid': error ? true : undefined,
        'aria-describedby': describedBy,
    } as const;

    let control;
    switch (field.type) {
        case 'textarea':
            control = (
                <textarea
                    {...common}
                    {...register(field.name)}
                    rows={field.rows ?? 3}
                    placeholder={field.placeholder}
                    className={`textarea w-full ${error ? 'textarea-error' : ''}`}
                />
            );
            break;
        case 'richText':
            control = (
                <Controller
                    control={formControl}
                    name={field.name}
                    render={({ field: { value, onChange, onBlur } }) => (
                        <RichTextEditor
                            id={id}
                            value={typeof value === 'string' ? value : ''}
                            onChange={onChange}
                            onBlur={onBlur}
                            invalid={!!error}
                            disabled={field.disabled}
                            describedBy={describedBy}
                        />
                    )}
                />
            );
            break;
        case 'image':
            control = (
                <Controller
                    control={formControl}
                    name={field.name}
                    render={({ field: { value, onChange } }) => (
                        <ImageUploadControl
                            id={id}
                            value={typeof value === 'string' ? value : ''}
                            onChange={onChange}
                            upload={field.upload}
                            urlFor={field.urlFor}
                            previewClassName={field.previewClassName}
                            disabled={field.disabled}
                            describedBy={describedBy}
                        />
                    )}
                />
            );
            break;
        case 'select':
            control = (
                <select {...common} {...register(field.name)} className={`select w-full ${error ? 'select-error' : ''}`}>
                    <option value="">{field.placeholder ?? 'Select...'}</option>
                    {field.options.map(option => (
                        <option key={option.value} value={option.value} disabled={option.disabled}>
                            {option.label}
                        </option>
                    ))}
                </select>
            );
            break;
        case 'radio':
            control = (
                <div className="flex flex-wrap gap-4" role="radiogroup" aria-labelledby={`${id}-label`}>
                    {field.options.map(option => (
                        <label key={option.value} className="flex cursor-pointer items-center gap-2">
                            <input
                                type="radio"
                                value={option.value}
                                disabled={field.disabled}
                                {...register(field.name)}
                                className="radio radio-sm"
                            />
                            {option.label}
                        </label>
                    ))}
                </div>
            );
            break;
        case 'checkboxGroup':
            control = (
                <Controller
                    control={formControl}
                    name={field.name}
                    render={({ field: { value, onChange } }) => {
                        const selected: string[] = Array.isArray(value) ? value : [];
                        return (
                            <div
                                className="flex max-h-40 flex-col gap-2 overflow-y-auto rounded-field border border-base-300 p-3"
                                role="group"
                                aria-labelledby={`${id}-label`}
                            >
                                {field.options.length === 0 && <span className="opacity-60">Nothing to choose from yet.</span>}
                                {/* A disabled option shows only while ticked, so it can be removed but not added. */}
                                {field.options.filter(option => !option.disabled || selected.includes(option.value)).map(option => (
                                    <label key={option.value} className="flex cursor-pointer items-center gap-2">
                                        <input
                                            type="checkbox"
                                            className="checkbox checkbox-sm"
                                            disabled={field.disabled}
                                            checked={selected.includes(option.value)}
                                            onChange={e =>
                                                onChange(
                                                    e.target.checked
                                                        ? [...selected, option.value]
                                                        : selected.filter(v => v !== option.value),
                                                )
                                            }
                                        />
                                        {option.label}
                                    </label>
                                ))}
                            </div>
                        );
                    }}
                />
            );
            break;
        case 'checkbox':
        case 'toggle':
            control = (
                <label className="flex cursor-pointer items-center gap-3">
                    <input
                        {...common}
                        type="checkbox"
                        {...register(field.name)}
                        className={field.type === 'toggle' ? 'toggle' : 'checkbox'}
                    />
                    <span>{field.label}</span>
                </label>
            );
            break;
        case 'number':
            control = (
                <input
                    {...common}
                    {...register(field.name, { setValueAs: v => (v === '' || v == null ? undefined : Number(v)) })}
                    type="number"
                    min={field.min}
                    max={field.max}
                    step={field.step}
                    placeholder={field.placeholder}
                    className={`input w-full ${errorClass}`}
                />
            );
            break;
        case 'password':
            control = (
                <PasswordInput
                    {...common}
                    {...register(field.name)}
                    placeholder={field.placeholder}
                    className={errorClass}
                />
            );
            break;
        default:
            control = (
                <input
                    {...common}
                    {...register(field.name)}
                    type={field.type}
                    placeholder={field.placeholder}
                    className={`input w-full ${errorClass}`}
                />
            );
    }

    const isSingleToggle = field.type === 'checkbox' || field.type === 'toggle';

    return (
        <fieldset className={`fieldset ${fullWidth ? 'md:col-span-2' : ''}`}>
            {!isSingleToggle && (
                <legend id={`${id}-label`} className="fieldset-legend">
                    <label id={`${id}-label`} htmlFor={field.type === 'radio' || field.type === 'richText' ? undefined : id}>
                        {field.label}
                    </label>
                </legend>
            )}
            {control}
            {error ? (
                <p id={`${id}-error`} role="alert" className="text-sm text-error">
                    {error}
                </p>
            ) : (
                field.description && (
                    <p id={`${id}-description`} className="label whitespace-normal">
                        {field.description}
                    </p>
                )
            )}
            {field.after}
        </fieldset>
    );
}
